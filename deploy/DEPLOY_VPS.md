# Deploy na VPS (Docker + Nginx do host)

A app escuta em `127.0.0.1:8090` e o Keycloak de demonstração em `127.0.0.1:8092`. O Nginx do host expõe as duas
pelo domínio `hub-moradia.vortexsoftware.tech`, sem nenhuma porta pública extra.

## Primeira instalação
```bash
git clone https://github.com/joaop-gregorioDS/vortex-hub-moradia.git ~/vortex-hub-moradia && cd ~/vortex-hub-moradia
cp .env.example .env
sed -i "s|^DB_PASSWORD=.*|DB_PASSWORD=$(openssl rand -hex 16)|; s|^JWT_KEY=.*|JWT_KEY=$(openssl rand -hex 32)|; s|^KC_ADMIN_PASSWORD=.*|KC_ADMIN_PASSWORD=$(openssl rand -hex 12)|" .env
chmod 600 .env
docker compose up -d --build
for i in $(seq 1 40); do curl -fs localhost:8090/health && break; sleep 3; done
```

## Nginx (limites anti-DDoS) + HTTPS
```bash
sudo cp deploy/nginx-antiddos.conf /etc/nginx/conf.d/hubm-antiddos.conf
sudo cp deploy/nginx-hub-moradia.conf /etc/nginx/sites-available/hub-moradia.vortexsoftware.tech
sudo ln -sf /etc/nginx/sites-available/hub-moradia.vortexsoftware.tech /etc/nginx/sites-enabled/
sudo nginx -t && sudo systemctl reload nginx
sudo certbot --nginx -d hub-moradia.vortexsoftware.tech   # use --reinstall se o certificado já existir
```

## Atualizar
```bash
cd ~/vortex-hub-moradia && git pull && docker compose up -d --build
```
As migrações do EF Core são aplicadas automaticamente na subida da app.

## Rollback
`docker compose down` neste diretório. Os outros projetos da VPS não são afetados.

## Produção real
- `Demo: "false"` desliga o atalho de login (código MFA na tela).
- Troque o Keycloak de demonstração pelo IdP corporativo, ajustando `Sso__Authority`, `Sso__ClientId`, `Sso__ClientSecret` e `SSO_REQUIRE_MFA=true`.
- Para proteção volumétrica (L3/L4), coloque o domínio atrás de um WAF/CDN.
