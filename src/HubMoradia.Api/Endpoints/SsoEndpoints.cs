using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using HubMoradia.Infrastructure.Persistence;
using HubMoradia.Application.Services;
using HubMoradia.Application.Abstractions;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace HubMoradia.Api.Endpoints;

public class SsoOptions
{
    public bool Enabled { get; set; }
    /// <summary>Issuer público do IdP (o que o navegador e o token enxergam). Ex.: https://idp/realms/hub</summary>
    public string Authority { get; set; } = "";
    /// <summary>URL de retaguarda (rede interna) para token/JWKS. Padrão = Authority.</summary>
    public string? InternalAuthority { get; set; }
    public string ClientId { get; set; } = "hub-moradia";
    public string ClientSecret { get; set; } = "";
    /// <summary>Exige que o IdP comprove MFA (claim amr contendo otp/mfa/hwk). Em produção: true.</summary>
    public bool RequireMfa { get; set; }
    public string ProviderName { get; set; } = "SSO corporativo";
}

/// <summary>
/// SSO por OpenID Connect (Authorization Code + PKCE, validação de id_token por JWKS, nonce e state).
/// Funciona com qualquer IdP OIDC (Keycloak, Microsoft Entra ID, etc.). Contas são provisionadas pelo
/// administrador: login por SSO de e-mail desconhecido é negado (Anexo VI: sem contas genéricas/convidadas).
/// </summary>
public static class SsoEndpoints
{
    private const string Cookie = "hub_sso";

    private static string B64(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public static void Map(WebApplication app, SymmetricSecurityKey key, SsoOptions o)
    {
        var g = app.MapGroup("/api/auth/sso");
        g.MapGet("/config", () => Results.Ok(new { enabled = o.Enabled, name = o.ProviderName }));
        if (!o.Enabled) return;

        var internalBase = (o.InternalAuthority ?? o.Authority).TrimEnd('/');
        var pub = o.Authority.TrimEnd('/');

        static string BaseUrl(HttpRequest r) => $"{r.Scheme}://{r.Host}";

        g.MapGet("/login", (HttpContext ctx) =>
        {
            var state = B64(RandomNumberGenerator.GetBytes(24));
            var nonce = B64(RandomNumberGenerator.GetBytes(24));
            var verifier = B64(RandomNumberGenerator.GetBytes(48));
            var challenge = B64(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
            var redirect = $"{BaseUrl(ctx.Request)}/api/auth/sso/callback";
            var payload = new JwtSecurityToken("hub-sso", "hub-sso",
                [new Claim("state", state), new Claim("nonce", nonce), new Claim("verifier", verifier), new Claim("redirect", redirect)],
                expires: DateTime.UtcNow.AddMinutes(10), signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));
            ctx.Response.Cookies.Append(Cookie, new JwtSecurityTokenHandler().WriteToken(payload),
                new CookieOptions { HttpOnly = true, Secure = ctx.Request.IsHttps, SameSite = SameSiteMode.Lax, MaxAge = TimeSpan.FromMinutes(10), Path = "/api/auth/sso" });
            var url = $"{pub}/protocol/openid-connect/auth?response_type=code&scope={Uri.EscapeDataString("openid email profile")}" +
                      $"&client_id={Uri.EscapeDataString(o.ClientId)}&redirect_uri={Uri.EscapeDataString(redirect)}" +
                      $"&state={state}&nonce={nonce}&code_challenge={challenge}&code_challenge_method=S256";
            return Results.Redirect(url);
        });

        g.MapGet("/callback", async (HttpContext ctx, string? code, string? state, string? error, IHubDb db, AuditService audit, IHttpClientFactory hf) =>
        {
            IResult Fail(string msg) => Results.Redirect($"/login?sso_error={Uri.EscapeDataString(msg)}");
            if (!string.IsNullOrEmpty(error)) return Fail("O provedor de identidade recusou o login.");
            if (string.IsNullOrEmpty(code) || string.IsNullOrEmpty(state)) return Fail("Resposta de SSO inválida.");
            if (!ctx.Request.Cookies.TryGetValue(Cookie, out var raw)) return Fail("Sessão de SSO expirada. Tente novamente.");
            ctx.Response.Cookies.Delete(Cookie, new CookieOptions { Path = "/api/auth/sso" });

            ClaimsPrincipal sp;
            try
            {
                sp = new JwtSecurityTokenHandler().ValidateToken(raw, new TokenValidationParameters
                {
                    ValidIssuer = "hub-sso", ValidAudience = "hub-sso", IssuerSigningKey = key, ClockSkew = TimeSpan.FromSeconds(30)
                }, out _);
            }
            catch { return Fail("Sessão de SSO inválida."); }
            if (sp.FindFirstValue("state") != state) return Fail("State inválido (possível CSRF).");

            var http = hf.CreateClient();
            var tokenRes = await http.PostAsync($"{internalBase}/protocol/openid-connect/token", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "authorization_code", ["code"] = code, ["redirect_uri"] = sp.FindFirstValue("redirect")!,
                ["client_id"] = o.ClientId, ["client_secret"] = o.ClientSecret, ["code_verifier"] = sp.FindFirstValue("verifier")!,
            }));
            if (!tokenRes.IsSuccessStatusCode) return Fail("Falha ao trocar o código de autorização.");
            var tok = JsonDocument.Parse(await tokenRes.Content.ReadAsStringAsync()).RootElement;
            var idToken = tok.GetProperty("id_token").GetString()!;

            var jwks = await http.GetStringAsync($"{internalBase}/protocol/openid-connect/certs");
            var result = await new JsonWebTokenHandler().ValidateTokenAsync(idToken, new TokenValidationParameters
            {
                ValidIssuer = pub, ValidAudience = o.ClientId, IssuerSigningKeys = new JsonWebKeySet(jwks).GetSigningKeys(), ClockSkew = TimeSpan.FromSeconds(60),
            });
            if (!result.IsValid) return Fail("id_token inválido.");
            var id = result.ClaimsIdentity;
            if (id.FindFirst("nonce")?.Value != sp.FindFirstValue("nonce")) return Fail("Nonce inválido.");

            var email = id.FindFirst("email")?.Value?.Trim().ToLowerInvariant();
            if (string.IsNullOrEmpty(email) || id.FindFirst("email_verified")?.Value == "false") return Fail("E-mail não verificado no provedor.");
            if (o.RequireMfa)
            {
                var amr = id.Claims.Where(c => c.Type == "amr").Select(c => c.Value.ToLowerInvariant()).ToList();
                if (!amr.Any(a => a is "otp" or "mfa" or "hwk" or "swk" or "fpt")) return Fail("O provedor não comprovou MFA para esta sessão.");
            }

            var u = await db.Users.FirstOrDefaultAsync(x => x.Email == email);
            if (u is null)
            {
                await audit.LogAsync(Actor.System, "sso.negado", email, "Usuário autenticado no IdP, mas não provisionado no Hub.");
                return Fail("Usuário não provisionado no Hub. Solicite acesso ao administrador.");
            }
            await audit.LogAsync(new Actor(u.Name, u.Role), "auth.login_sso", u.Email, $"Login via {o.ProviderName}.", "dados de identificação do usuário", "execução de contrato (art. 7º, V, LGPD)");
            var access = HubEndpoints.IssueAccess(key, u);
            return Results.Redirect($"/sso-complete#token={Uri.EscapeDataString(access)}");
        });
    }
}
