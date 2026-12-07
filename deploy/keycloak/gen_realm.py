# -*- coding: utf-8 -*-
"""Gera deploy/keycloak/hub-realm.json (IdP OIDC de demonstração com os mesmos e-mails do seed do Hub)."""
import json
from pathlib import Path

users = [
    ("gestor@demo.hub", "Gestora do Hub"), ("financeiro@demo.hub", "Analista do Agente Financeiro"),
    ("analista@vilanova.demo", "Analista Municipal Vila Nova"), ("analista@santaaurora.demo", "Analista Municipal Santa Aurora"),
    ("analista@portoverde.demo", "Analista Municipal Porto Verde"), ("concessionaria@vilanova.demo", "Concessionária de Água e Energia"),
    ("orgao@vilanova.demo", "Órgão Ambiental e Bombeiros"), ("orgao@santaaurora.demo", "Órgão Ambiental e Bombeiros"),
    ("incorporadora@cerrado.demo", "Incorporadora Cerrado"), ("rt@cerrado.demo", "Responsável Técnico Cerrado"),
    ("incorporadora@horizonte.demo", "Incorporadora Horizonte"),
]
realm = {
    "realm": "hub", "enabled": True, "displayName": "Vortex Hub Moradia — SSO (demonstração)",
    "sslRequired": "external", "registrationAllowed": False, "bruteForceProtected": True, "failureFactor": 5,
    "loginWithEmailAllowed": True, "duplicateEmailsAllowed": False,
    "clients": [{
        "clientId": "hub-moradia", "name": "Hub Moradia B2G", "enabled": True, "protocol": "openid-connect", "publicClient": False,
        "secret": "demo-client-secret-troque-em-producao", "standardFlowEnabled": True, "directAccessGrantsEnabled": False,
        "implicitFlowEnabled": False, "serviceAccountsEnabled": False,
        "redirectUris": [
            "https://hub-moradia.vortexsoftware.tech/api/auth/sso/callback",
            "http://localhost:5280/api/auth/sso/callback", "http://localhost:8090/api/auth/sso/callback", "http://localhost:8093/api/auth/sso/callback",
        ],
        "attributes": {"pkce.code.challenge.method": "S256"},
    }],
    "users": [{
        "username": e, "email": e, "emailVerified": True, "enabled": True, "firstName": n, "lastName": "Demo",
        "credentials": [{"type": "password", "value": "Vortex@2026", "temporary": False}],
    } for e, n in users],
}
Path(__file__).with_name("hub-realm.json").write_text(json.dumps(realm, ensure_ascii=False, indent=2), encoding="utf8")
print("ok")
