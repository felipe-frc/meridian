# Threat Model & Avaliação de Segurança — Meridian v3.2.0

## 1. Escopo e fronteiras de confiança

O **Meridian — Global Financial Intelligence** é um portal público **sem contas de usuário, sem autenticação de sessão e sem armazenamento de dados pessoais no servidor**.

```mermaid
flowchart LR
  U["Navegador (Usuário)"] -->|"HTTPS / TLS 1.3"| V["Vercel CDN (Front-end estático)"]
  U -->|"HTTPS / CORS restrito"| A["Azure App Service F1 (ASP.NET Core .NET 10)"]
  A -->|"TLS + channel_binding (Pooler)"| N["Neon PostgreSQL 18 (sa-east-1)"]
  A -->|"rediss:// TLS nativo"| R["Upstash Redis (sa-east-1)"]
  A -->|"HTTPS (sem chaves expostas)"| P["Provedores Financeiros Oficiais"]
  G["GitHub Actions (main)"] -->|"GitHub OIDC (sem secret fixo)"| A
```

---

## 2. Modelagem STRIDE por fronteira

| Fronteira / Ameaça | STRIDE | Controle implementado | Risco residual |
| --- | --- | --- | --- |
| Spoofing de origem / cabeçalhos de proxy | **S** | `ForwardedHeaders` (`ForwardLimit=1`) habilitado apenas atrás do Azure App Service; rate limit por `RemoteIpAddress`; CORS restrito a `https://meridian-gfi.vercel.app` | Baixo |
| Tampering de dados financeiros ou respostas | **T** | HTTPS obrigatório (`301` + HSTS), TLS `1.2+`, `decimal` 128-bit sem IEEE 754, constraints SQL e índices únicos naturais, migrations versionadas | Baixo |
| Repudiation de deployments ou chamadas | **R** | `X-Correlation-ID` sanitizado, logs JSON estruturados em UTC, `ingestion_runs` no PostgreSQL, `build-commit.txt` + `$GITHUB_STEP_SUMMARY` no deploy OIDC | Baixo |
| Information Disclosure de segredos ou stack traces | **I** | Chaves somente no Azure App Settings / DPAPI local; `RemoveAllLoggers()` em clientes EIA/BEA; exclusão de traces para hosts com query key; `ProblemDetails` RFC 9457 sem stack trace; `/openapi/v1.json` retorna `404` em produção; sem header `Server`; Gitleaks em CI | Baixo |
| Denial of Service / exaustão de cotas gratuitas | **D** | Rate limiting distribuído via Lua em Redis (`60 req/min/IP`) com fallback local; cache L1 (`IMemoryCache`, `SizeLimit=512`) + L2 (Redis) + single-flight; limite de corpo `64 KB`; timeouts, retry com jitter e circuit breaker (Polly); `ExternalCallsDisabled` em benchmarks | Médio (limites de CPU/dia no Azure F1) |
| Elevation of Privilege em CI/CD | **E** | `permissions: {}` padrão no `security.yml`; `workflow_run` exige `event == 'push'` e `head_repository.full_name == github.repository`; guarda anti-commit superado; UAMI `meridian-github-oidc` restrita a `Website Contributor` somente em `meridian-gfi-api`; Actions fixadas por SHA | Baixo |

---

## 3. Avaliação OWASP Top 10 (2021) & API Security Top 10 (2023)

| Referência | Status / Evidência |
| --- | --- |
| **A01 Broken Access Control / API1-API5** | N/A para contas (portal público sem login); zero endpoints administrativos públicos; CORS restrito |
| **A02 Cryptographic Failures** | TLS obrigatório em Vercel, Azure (`minTlsVersion=1.2`, FTPS `Disabled`), Neon (`sslmode=require`, `channel_binding=require`) e Upstash (`rediss://`) |
| **A03 Injection (SQL/XSS/CSV/Log)** | Queries EF Core parametrizadas; `EF.Functions.ILike` com escape explícito de `\`, `%`, `_`; CSP estrita no front-end e API (`default-src 'none'`); neutralização de formula injection em `csvExport.ts`; `LogSanitizer` contra CR/LF |
| **A04 Insecure Design / API4** | Governança explícita de 22 provedores; provedores restritos retornam lista vazia sem tráfego externo; rate limiting + limite de corpo `64 KB` + paginação limitada |
| **A05 Security Misconfiguration / API8** | Headers `HSTS`, `X-Content-Type-Options: nosniff`, `X-Frame-Options: DENY`, `Referrer-Policy`, `Permissions-Policy`, `CSP`; Roslyn `latest-recommended` com `TreatWarningsAsErrors=true`; Docker `USER $APP_UID` |
| **A06 Vulnerable Components** | `npm audit` = `0` vulnerabilidades; `dotnet list --vulnerable` = `0`; Dependabot, Trivy + CycloneDX SBOM ativos (`actions/dependency-review-action` avaliado no PR #40 e pendente de habilitação do *Dependency Graph* em `Settings → Code security`) |
| **A07 Auth Failures** | Sem autenticação de usuários finais; CI/CD usa OIDC sem chaves fixas |
| **A08 Software Integrity / API10** | GitHub Actions fixadas por commit SHA; validação estrita de payloads de provedores externos antes de persistir |
| **A09 Logging & Monitoring** | OpenTelemetry, logs estruturados JSON UTC, `X-Correlation-ID`, `/health/live` e `/health/ready` sem dados sensíveis |
| **A10 SSRF / API7** | Nenhuma URL arbitrária aceita do cliente; `ProviderOptions.Validate` exige HTTPS em todas as base URLs configuradas |

---

## 4. OWASP ASVS L2 (autoavaliação honesta) & OpenSSF Scorecard

- **Cobertura forte:** V4/V5 (validação de entrada e codificação), V9 (comunicação criptografada), V10 (dependências e segredos), V12/V13 (configuração de API, headers, rate limiting, `ProblemDetails`), V14 (build determinístico e containers não-root).
- **Lacunas conhecidas (não declaramos conformidade integral):**
  - Sem WAF dedicado na borda gratuita (mitigação parcial via Vercel/Azure edge + rate limit).
  - Sem teste de penetração manual independente de terceiros.
  - Identificação final do controlador/DPO na página `/privacy` pendente para eventual adoção de domínio próprio e operação comercial.

---

## 5. Rotação de credenciais e resposta a incidentes

| Credencial | Periodicidade recomendada | Local | Procedimento |
| --- | --- | --- | --- |
| Neon (`NeonDirect`/`NeonPooled`) | 180 dias ou suspeita | Neon Console + Azure App Settings + DPAPI | Rotacionar senha no Neon → atualizar `ConnectionStrings__AuroraDb` no Azure → atualizar `DPAPI` local |
| Upstash (`UpstashRedis`) | 180 dias ou suspeita | Upstash Console + Azure App Settings + DPAPI | Rotacionar token no Upstash → atualizar `ConnectionStrings__Redis` → validar `/health/ready` |
| EIA / BLS / BEA | 365 dias ou revogação | Portais oficiais + Azure App Settings + DPAPI | Gerar nova chave → atualizar App Settings + `Save-AuroraSecret.ps1` |
| GitHub OIDC (`meridian-github-oidc`) | Sem segredo fixo | Azure Entra ID | Revisar role `Website Contributor` e subject federado semestralmente |

### Resposta a incidentes
1. **Conter:** revogar/rotacionar imediatamente a credencial afetada ou bloquear origem abusiva; em defeito de release, executar rollback via `workflow_dispatch` em `backend-deploy.yml` ou `vercel promote`.
2. **Investigar:** correlacionar `X-Correlation-ID`, logs do Azure (`az webapp log tail`), `ingestion_runs` no Neon e métricas Upstash.
3. **Recuperar:** restaurar backup validado (`pg_dump -Fc`) se houver corrupção de dados; revalidar `/health/ready` e `/api/v1/providers`.
4. **Registrar:** documentar causa raiz, impacto e ação preventiva (política pública de reporte em [`SECURITY.md`](../../SECURITY.md)).

---

## 6. Hardening Final & OWASP ZAP Baseline (`v3.2.0`)

- **Endpoint público `/health/ready`:** payload reduzido exclusivamente a `{"status","database","cache"}` (removidos `version`, `l1Cache` e contagens internas de `providers`; validado em `FinancialPlatformIntegrationTests`).
- **OWASP ZAP Baseline (`ghcr.io/zaproxy/zaproxy:stable`, rede Docker isolada):**
  - **API (`GET /api/v1/currencies` na rede isolada):** `FAIL=0`, `PASS=66`, `WARN=2` (`CORP` ausente `[90004]` corrigido com `Cross-Origin-Resource-Policy: cross-origin`; cache em `404` `[10049]` é informativo/benigno).
  - **Front-end (`http://frontend:8080`):** `FAIL=0`, `PASS=63`, `WARN=5` (adicionados `Cross-Origin-Opener-Policy: same-origin`, `Cross-Origin-Resource-Policy: cross-origin` e replicados `Permissions-Policy`/`X-Frame-Options`/`Referrer-Policy` no bloco `/assets/` em `frontend/nginx.conf` e em `vercel.json`).
  - **Exceções intencionais documentadas:** `script-src 'unsafe-inline'` e ausência de `COEP: require-corp` são mantidos exclusivamente para compatibilidade com os widgets oficiais *display-only* do TradingView.
- **Estado GitHub verificado (somente leitura):** `secret_scanning=enabled`, `secret_scanning_push_protection=enabled`, `dependabot_security_updates=disabled`, `vulnerability-alerts=404`, `dependency-graph=404`. Para reativar `actions/dependency-review-action`, o proprietário deve habilitar **Dependency Graph** e **Dependabot alerts** em `Settings → Code security`.
