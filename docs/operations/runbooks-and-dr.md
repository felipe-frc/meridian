# Confiabilidade, Runbooks e Disaster Recovery — Meridian v3.2.0

## 1. Avaliação de ingestão financeira independente (restrição R$ 0,00)

Avaliamos três alternativas para desacoplar o `ScheduledIngestionHostedService` do ciclo de vida do Azure App Service Free F1:

| Alternativa | Prós | Riscos / Custo | Decisão |
| --- | --- | --- | --- |
| **Azure Functions (Consumption)** | Execução agendada independente | Exige Azure Storage Account (armazenamento/transações podem gerar cobrança após cota mínima ou em créditos estudantis) | Descartada sob meta estrita R$ 0,00 |
| **Azure Container Apps Jobs** | Executa imagem Docker agendada | Exige Log Analytics + ACR (ou pull externo) com risco de consumo de créditos ao exceder franquia gratuita | Descartada sob meta estrita R$ 0,00 |
| **GitHub Actions agendado (`cron`)** | Minutos ilimitados gratuitos em repositório público; aderente aos Termos de Uso; zero *keep-alive* artificial no Azure F1 | Jitter de agendamento (`15–60 min`), pausa automática após `60` dias sem atividade no repositório e necessidade de duplicar credenciais Neon/provedores em GitHub Secrets | **Viável como opção futura**, dependente de autorização explícita do proprietário para replicar segredos |
| **`ScheduledIngestionHostedService` + lease PostgreSQL** | Zero custo adicional; idempotência garantida por `pg_try_advisory_xact_lock`; preserva última observação válida em falhas | Não roda enquanto o worker F1 está suspenso por inatividade | **Mantida** até eventual aprovação de orçamento cloud ou replicação de segredos no GitHub |

Não são utilizadas requisições artificiais para impedir a suspensão do Azure F1.

---

## 2. SLIs e SLOs (metas operacionais — não representam SLA garantido)

> **Transparência:** os valores abaixo são **objetivos de serviço (SLOs)** sob infraestrutura gratuita e **não** devem ser interpretados como uptime histórico medido ou garantia contratual de alta disponibilidade.

| SLI | Meta (SLO) | Limitação gratuita |
| --- | --- | --- |
| Disponibilidade `/health/live` (serviço ativo) | ≥ 99,0% (com cold starts excluídos de timeout curto) | Azure F1 suspende após inatividade |
| Latência `p95` em leituras quentes (L1/L2) | ≤ 500 ms (produção) / ≤ 50 ms (lab local) | Cold start Neon + F1 pode ultrapassar 3–15 s |
| Taxa de erros internos (`HTTP 5xx`) | < 0,1% | Falhas externas degradam para snapshot persistido |
| Integridade financeira | 100% (decimal 128-bit + constraints SQL) | Sem interpolação nem dados fictícios |
| Freshness de séries | Reflete `lastValidObservationDate` real | Atualização ocorre a cada `120 min` quando ativo |

---

## 3. RTO e RPO

| Cenário | RPO alvo | RTO alvo | Procedimento |
| --- | --- | --- | --- |
| Regressão de código na API | 0 | ≤ 5 min | Rollback via `workflow_dispatch` em `backend-deploy.yml` para SHA anterior |
| Regressão no front-end | 0 | ≤ 2 min | `vercel promote <deployment-url>` |
| Corrupção ou perda lógica no PostgreSQL | Último backup lógico validado | ≤ 30 min | Restaurar `pg_dump -Fc` (`aurora_fx_pre_cloud_*.dump` em `%LOCALAPPDATA%\AuroraFX\Backups\`) em banco limpo/Neon e validar contagens |
| Indisponibilidade Upstash Redis | 0 (cache efêmero) | 0 (automático) | Degradação imediata para cache L1 em memória + rate limiter local + PostgreSQL autoritativo |
| Indisponibilidade de provedor externo | 0 (último dado válido) | Automático | Circuit breaker Polly + fallback para observações persistidas; `ecb-data` trata janelas vazias como `empty` |

*Evidência verificada (backup + migration `Up`/`Down`):*
- Simulacro de restauração não destrutivo (`aurora_fx_restore_verify`) confirmou paridade integral das 7 tabelas financeiras (`currencies=33`, `providers=6`, `exchange_rates=2477`, `economic_indicators=7302`, `commodity_observations=1646`, `economic_calendar_events=76`, `market_asset_snapshots=11`).
- Drill isolado da migration `20261219160000_AddExchangeRateBaseLatestIndex` em `aurora_fx_mig_verify` (restaurado de `aurora_fx_pre_cloud_20261219_085938.dump`): `Up` (`CREATE INDEX ix_exchange_rates_base_ref_ingested_desc`) em **`202,2 ms`** (`120 kB`, lock `SHARE` breve, não bloqueia leituras), `Down` (`DROP INDEX`) em **`149,7 ms`**, mantendo `2.477` linhas íntegras.
- Pipeline `.github/workflows/backend-deploy.yml` inclui etapa protegida de migration (`--migrate-only`) antes do deploy Azure quando o segredo `NEON_DIRECT_CONNECTION_STRING` estiver configurado.

---

## 3.1 Custo operacional de comandos Redis (Rate Limiting vs. Upstash Free)

- Cada requisição `/api/v1/*` executa **`1` `EVAL` Lua atômico** no Redis (`INCR` + `EXPIRE` na criação da janela) — independente do cache L1, pois o limite é distribuído por IP entre réplicas.
- Em *hits* da camada L1 (`IMemoryCache`, TTL ≤ `30 s`), leituras adicionais de dados no L2 (`GET`/`SET`) são evitadas.
- **Teto prático no Upstash Free (`500.000` comandos/mês):** ~`450.000–500.000` requisições `/api/v1/*` por mês (`~15.000/dia`), com degradação automática para rate limiter local em caso de exaustão ou indisponibilidade do Redis.

---

## 4. Runbooks operacionais

### A. API `/health/ready` reporta `database: "Unreachable"`
1. Verificar status do projeto Neon no console (`sa-east-1`) e cota de compute-hours.
2. Confirmar se `ConnectionStrings__AuroraDb` aponta para o endpoint `-pooler.` com `sslmode=require`.
3. Inspecionar logs via `az webapp log tail --name meridian-gfi-api --resource-group meridian-rg`.

### B. API `/health/ready` reporta `cache: "Degraded"`
1. Verificar uso e cota mensal no console Upstash (`meridian-cache`).
2. Confirmar que o cache L1 e o PostgreSQL continuam servindo leituras normalmente (sem `HTTP 5xx`).
3. Checar `evicted_keys` e `used_memory_human` via `redis-cli --tls INFO memory`.

### C. Provedor financeiro degradado ou rate-limited
1. Consultar `GET /api/v1/providers` (`healthStatus`, `freshnessState`, `lastValidObservationDate`).
2. Se `RateLimitReached` (`429`), aguardar janela oficial do provedor; não contornar cotas.
3. Confirmar que `coingecko`, `brapi`, `alpha-vantage` e `market-indices-licensed` permanecem `LicenseRestricted`.

### D. Rollback de produção
1. API: `GitHub Actions → Deploy Back-end (Azure) → Run workflow` informando o commit SHA estável em `ref`.
2. Front-end: promover o deployment saudável anterior na Vercel.
3. Validar `/health/live`, `/health/ready` e navegação principal em `https://meridian-gfi.vercel.app`.
