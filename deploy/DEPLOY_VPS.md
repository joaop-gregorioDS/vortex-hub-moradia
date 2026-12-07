# Deploy do Hub Moradia na VPS (Docker + Nginx do host)

Estado da VPS (lido em 20/11/2026): Nginx do host ativo (80/443), containers de outros projetos em portas 127.0.0.1 (3050, 3100, 3110, 5050, 5060, 5187, 8080, 8085–8089).
O Hub Moradia usa **127.0.0.1:8090** (livre) e **não** abre porta pública.

## 0. DNS (no painel do seu domínio)
Registro **A**: `hub-moradia.vortexsoftware.tech` → `2.25.126.53`. Confira com `getent hosts hub-moradia.vortexsoftware.tech`.

## 1. Código na VPS (repo privado → use uma deploy key somente leitura)
```bash
ssh-keygen -t ed25519 -f ~/.ssh/hub_moradia_deploy -N "" -C "hub-moradia-deploy"
cat ~/.ssh/hub_moradia_deploy.pub     # GitHub > repo hub-moradia > Settings > Deploy keys > Add (sem write)
printf 'Host gh-hub\n  HostName github.com\n  User git\n  IdentityFile ~/.ssh/hub_moradia_deploy\n  IdentitiesOnly yes\n' >> ~/.ssh/config
git clone gh-hub:joaop-gregorioDS/hub-moradia.git ~/hub-moradia && cd ~/hub-moradia
```

## 2. Segredos e subida (inclui o IdP OIDC de demonstração — Keycloak em /sso)
```bash
cp .env.example .env
sed -i "s|^DB_PASSWORD=.*|DB_PASSWORD=$(openssl rand -hex 16)|; s|^JWT_KEY=.*|JWT_KEY=$(openssl rand -hex 32)|; s|^KC_ADMIN_PASSWORD=.*|KC_ADMIN_PASSWORD=$(openssl rand -hex 12)|" .env
chmod 600 .env
docker compose up -d --build
sleep 40; curl -s localhost:8090/health; curl -s localhost:8090/api/auth/sso/config
```

## 3. Nginx (com camada Anti-DDoS) + HTTPS
```bash
sudo cp deploy/nginx-antiddos.conf /etc/nginx/conf.d/hubm-antiddos.conf
sudo cp deploy/nginx-hub-moradia.conf /etc/nginx/sites-available/hub-moradia.vortexsoftware.tech
sudo ln -sf /etc/nginx/sites-available/hub-moradia.vortexsoftware.tech /etc/nginx/sites-enabled/
sudo nginx -t && sudo systemctl reload nginx
sudo certbot --nginx -d hub-moradia.vortexsoftware.tech    # exige o DNS já propagado
```
> **Atualização de um deploy já existente:** o site já tem bloco 443 do certbot. Para aplicar o novo arquivo sem perder o TLS,
> rode `sudo certbot --nginx -d hub-moradia.vortexsoftware.tech --reinstall` depois de copiar os arquivos (ou reaplique o bloco 443 manualmente).
> Atualizar o código: `cd ~/hub-moradia && git pull && docker compose up -d --build`.

## Segurança: SSO e Anti-DDoS
- **SSO (OIDC):** o Hub fala OpenID Connect (Authorization Code + PKCE). O Keycloak do compose é só IdP de demonstração (usuários = e-mails do seed, senha `Vortex@2026`).
  Em produção, aponte `Sso__Authority`, `Sso__ClientId`, `Sso__ClientSecret` para o IdP corporativo e use `SSO_REQUIRE_MFA=true`. Troque o segredo do cliente do realm.
- **Anti-DDoS:** L7 já ativo (limite de taxa e concorrência na aplicação, `limit_req`/`limit_conn` + timeouts no Nginx). A camada volumétrica L3/L4 exige WAF/CDN na frente
  (ex.: Cloudflare com proxy ligado no registro DNS) — decisão e configuração suas; sem isso, **não declare proteção volumétrica**.

## Observações
- `Demo: "true"` no compose liga o atalho de login do avaliador (código MFA exibido). Em produção real, use `false`.
- Memória livre da VPS é folgada (≈10 GiB disponíveis); o Hub usa ~300 MB.
- Rollback: `docker compose down` e remover o link em `sites-enabled`. Não toca nos outros projetos.
