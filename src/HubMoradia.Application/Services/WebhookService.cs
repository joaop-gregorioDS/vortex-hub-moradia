using Microsoft.Extensions.Logging;
using HubMoradia.Application.Abstractions;
using System.Text;
using System.Text.Json;
using HubMoradia.Domain;
using Microsoft.EntityFrameworkCore;

namespace HubMoradia.Application.Services;

/// <summary>Emite eventos assinados (HMAC-SHA256) para módulos/GovTechs externos inscritos.</summary>
public class WebhookService(IHubDb db, IHttpClientFactory http, ILogger<WebhookService> log)
{
    public async Task EmitAsync(string ev, object data)
    {
        var subs = await db.Webhooks.Where(w => w.Active).ToListAsync();
        var payload = JsonSerializer.Serialize(new { @event = ev, at = DateTime.UtcNow, data });
        foreach (var s in subs.Where(s => s.Events == "*" || s.Events.Split(',').Contains(ev)))
        {
            var sig = Hashing.Hmac(s.Secret, payload);
            var d = new WebhookDelivery { SubscriptionId = s.Id, Event = ev, Payload = payload, Signature = sig, At = DateTime.UtcNow };
            if (s.Url.StartsWith("internal://"))
            {
                d.StatusCode = 202; d.Result = "Entregue ao módulo interno simulado.";
            }
            else
            {
                try
                {
                    var c = http.CreateClient(); c.Timeout = TimeSpan.FromSeconds(4);
                    var req = new HttpRequestMessage(HttpMethod.Post, s.Url) { Content = new StringContent(payload, Encoding.UTF8, "application/json") };
                    req.Headers.Add("X-Hub-Signature", "sha256=" + sig);
                    req.Headers.Add("X-Hub-Event", ev);
                    var r = await c.SendAsync(req);
                    d.StatusCode = (int)r.StatusCode; d.Result = r.IsSuccessStatusCode ? "OK" : "Falha HTTP";
                }
                catch (Exception ex) { d.Result = "Erro: " + ex.GetType().Name; log.LogWarning(ex, "Webhook {Url} falhou", s.Url); }
            }
            db.WebhookDeliveries.Add(d);
        }
        await db.SaveChangesAsync();
    }
}
