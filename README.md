# Vortex Hub Moradia — Angular + C# / .NET 10

PoC de uma **plataforma B2G para licenciamento e regularização de empreendimentos habitacionais**:
um único fluxo rastreável entre incorporadoras, municípios, concessionárias, órgãos externos e agente financeiro.

> Projeto de portfólio da **Vortex Software**, construído a partir dos requisitos públicos de um edital de inovação
> para habitação (2026). É independente e não tem vínculo com o órgão contratante. Todos os dados são sintéticos.

**Demo:** https://hub-moradia.vortexsoftware.tech · **API (OpenAPI):** https://hub-moradia.vortexsoftware.tech/docs

## O problema
No licenciamento habitacional, documentos, sistemas e prazos ficam espalhados entre muitos atores. O resultado é
retrabalho, pouca rastreabilidade e nenhuma visão do todo. A PoC mostra uma "espinha dorsal" aberta que organiza o fluxo,
sem tirar dos entes públicos a competência de decidir.

## O que a aplicação faz
- **Workflow configurável por município**: etapas, responsáveis, prazos (SLA) e documentos exigidos, com versionamento.
  Processos em andamento mantêm a versão em que começaram.
- **Decisão humana, sempre**: cada etapa só pode ser decidida pelo perfil competente, com parecer obrigatório. Devolver
  uma etapa gera uma exigência, e a reanálise volta com prazo reduzido.
- **Gestão documental**: versões com hash SHA-256, validade, pendências e histórico.
- **IA assistiva e rule-checking explicáveis**: classificação de documentos, documento vencido, ART/RRT sem registro,
  coeficiente de aproveitamento acima do plano diretor, viabilidade negativa. São sugestões que um humano aceita ou rejeita.
- **Painel gerencial**: KPIs, ritmo semanal, cumprimento de SLA, mapa georreferenciado (Leaflet) e processos em risco.
- **API aberta**: REST v1 com chave de API por escopo, webhooks assinados (HMAC-SHA256) e um módulo externo simulado.
- **Segurança e LGPD**: senha (PBKDF2) + MFA TOTP, **SSO OpenID Connect** (Authorization Code + PKCE), RBAC por perfil e
  município, limites de taxa e de concorrência (anti-abuso/DDoS L7), trilha de auditoria encadeada por hash com
  verificação de integridade, e registro de operações de tratamento de dados.

## Arquitetura
```
web/  Angular 22 (standalone, Signals, httpResource, rotas lazy, interceptor e guard funcionais, zoneless)
src/
  HubMoradia.Domain          entidades e regras do domínio
  HubMoradia.Application     casos de uso: workflow, documentos, IA assistiva, auditoria, webhooks (porta IHubDb)
  HubMoradia.Infrastructure  EF Core + PostgreSQL, migrações versionadas, seed sintético, injeção de dependência
  HubMoradia.Api             ASP.NET Core minimal APIs, JWT, SSO OIDC, rate limiting, OpenAPI; serve o SPA
tests/
  HubMoradia.UnitTests       regras (TOTP RFC 6238, cadeia de auditoria, rule-checking, classificação)
  HubMoradia.IntegrationTests API real contra PostgreSQL efêmero (Testcontainers)
e2e/  Playwright (login + MFA, rule-checking, RBAC, rota protegida)
deploy/  Nginx (proxy + limites anti-DDoS) e realm Keycloak de demonstração
```

### Decisões de projeto
| Decisão | Motivo |
|---|---|
| Clean Architecture com a porta `IHubDb` | O domínio e os casos de uso não dependem de ASP.NET; a Infrastructure só implementa a persistência |
| Migrações EF Core aplicadas no deploy | Controle de alteração de esquema versionado e auditável |
| Trilha de auditoria encadeada por hash | Qualquer alteração ou remoção de registro é detectável (`/api/audit/verify`) |
| IA determinística e explicável | Cada apontamento diz qual regra disparou; um LLM pode entrar no mesmo ponto de extensão |
| Angular zoneless com Signals e `httpResource` | Estado reativo e explícito, sem `zone.js`; o E2E pegou e garantiu isso no login |
| SSO pelo protocolo, não pelo fornecedor | Funciona com Keycloak, Entra ID ou outro IdP OIDC; usuário não provisionado é negado |

## Rodar localmente
Pré-requisitos: .NET 10 SDK, Node 22 e Docker.
```bash
docker run -d --name hubm-pg -e POSTGRES_DB=hubmoradia -e POSTGRES_USER=hub -e POSTGRES_PASSWORD=hub -p 127.0.0.1:5433:5432 postgres:16-alpine
cd web && npm ci && npx ng build && cd ..
dotnet run --project src/HubMoradia.Api --urls http://localhost:5280
```
Abra http://localhost:5280 e escolha um perfil de demonstração (senha `Vortex@2026`; o código MFA aparece na tela).
Para desenvolver o frontend: `cd web && npx ng serve` (proxy para a API em 5280).

Stack completa (Postgres + Keycloak + app): `cp .env.example .env` (ajuste os valores) e `docker compose up -d --build`.

## Testes
```bash
dotnet test                       # 8 de unidade + 7 de integração (precisa do Docker)
cd web && npx ng test --watch=false
cd e2e && npm ci && npx playwright test   # com a app rodando em E2E_BASE_URL (padrão http://localhost:5280)
```
O GitHub Actions roda tudo, com o E2E contra a stack Docker completa.

## Limites declarados
OCR de PDF/imagem e conector BIM/CDE real são evolução. O Keycloak do compose é um IdP de demonstração. A proteção
volumétrica (L3/L4) depende de WAF/CDN na frente. As linhas de base dos indicadores são hipóteses.
