# Meridian — Engineering Excellence 3.2.0: Baseline e Matriz de Aceite

Este documento consolida a metodologia, o ambiente, as ferramentas, os resultados comparativos (**antes vs. depois**) nas **16 dimensões obrigatórias** e as limitações conhecidas do ciclo **Engineering Excellence 3.2.0** (branch `feat/engineering-excellence`, referência anterior `v3.1.0` / `main` `51807c3`).

> **Princípio de transparência metodológica:**
> - Métricas de laboratório/ambiente local (**Lighthouse sobre `vite preview`**, **k6 em Docker Desktop**, **Coverlet em `Aurora.UnitTests`**) são explicitamente separadas de telemetria real de produção (**Vercel CDN**, **Azure App Service Linux F1**, **Neon Free**, **Upstash Free**).
> - Métricas automatizadas são distinguidas de avaliações qualitativas. Nenhuma meta não atingida é arredondada, mascarada ou declarada como concluída.
> - **INP de campo (CrUX/RUM)** e **uptime histórico/SLA** não são declarados sem coleta real suficiente em produção.

---

## 1. Ambiente, Ferramentas e Versões

| Componente | Versão / Especificação |
| :--- | :--- |
| Host de laboratório | Windows, Intel Core i5-13420H (`8C/12T`), `15,67 GB` RAM |
| Docker Desktop | `29.10.1` (`12` vCPUs, `7,593 GiB` RAM disponíveis) |
| Front-end | Node `v24.14.1`, npm `11.11.0`, React `19`, TypeScript `5`, Vite `8.4.0`, Tailwind CSS `4` |
| Back-end | `.NET SDK 10.0.404` (`net10.0`), ASP.NET Core 10 LTS, EF Core 10 / Npgsql |
| Dados & Cache (local) | PostgreSQL `17-alpine`, Redis `7.4-alpine` |
| Dados & Cache (produção) | Neon PostgreSQL `18` Free (`sa-east-1`), Upstash Redis Free TLS (`sa-east-1`) |
| Hospedagem (produção) | Vercel (`meridian-gfi.vercel.app`), Azure App Service Linux Free F1 (`brazilsouth`) |
| Testes & Qualidade | Vitest `4`, Playwright (Chromium), xUnit, NetArchTest, Coverlet `6.0.4`, Roslyn `latest-recommended` |
| Performance & Segurança | Grafana k6 `0.54.0`, Lighthouse (Chrome headless), Gitleaks, Trivy, CodeQL, Dependency Review |
| Infrastructure as Code | Azure Bicep CLI `0.50.24` |

---

## 2. Matriz Comparativa Obrigatória (16 Dimensões)

| # | Dimensão / Indicador | Resultado Anterior (`v3.1.0`) | Resultado Posterior (`v3.2.0` branch) | Meta | Variação | Metodologia | Evidência | Status | Limitações |
| :-: | :--- | :--- | :--- | :--- | :--- | :--- | :--- | :---: | :--- |
| 1 | **Arquitetura de software** | Monólito modular (`NetArchTest` 3/3); sem `.editorconfig` nem Bicep | Monólito modular preservado (`NetArchTest` 3/3); `Directory.Build.props` + `.editorconfig`; `infra/azure/` | Clean Architecture sem regressões | Estável (+IaC e analisadores) | Automatizada + revisão estrutural | `Aurora.ArchitectureTests` `3/3`, `main.bicep` | ✅ Atendida | Não inclui microserviços por decisão deliberada |
| 2 | **Engenharia de software** | 3 arquivos UI mortos; sem Roslyn `latest-recommended`; 10 avisos reais potenciais | 3 arquivos UI mortos removidos; Roslyn `latest-recommended` + `TreatWarningsAsErrors=true`; 10 achados corrigidos | 0 erros de build/lint, baixo acoplamento | `0` avisos/erros em 7 projetos `.NET` | Automatizada | `dotnet build -c Release` (`0 W / 0 E`), `eslint` (`0 E`) | ✅ Atendida | Duplicação quantitativa não medida por ferramenta dedicada |
| 3 | **Qualidade de código** | `semver` moderada; `EF` usando `.ToLower().Contains`; `CA1826`/`CA1862`/`CA1869` | `npm audit` `0` vuln.; `EF.Functions.ILike` com escape; `JsonSerializerOptions.Web`; `0` erros TS/ESLint | 0 erros lint, 0 findings críticos | `-100%` vuln. npm e `-100%` warnings Roslyn | Automatizada | `npm audit` (`0`), `tsc --noEmit` (`0`), `dotnet build` (`0`) | ✅ Atendida | Regras puramente estilísticas documentadas em `backend/.editorconfig` |
| 4 | **Performance front-end (Desktop / Mobile)** | Live Vercel — Desktop Perf **`72`** (71–75), Mobile Perf **`57`** (57–62); `GlobeStage` `2.020,7 kB` | Local `vite preview` — Desktop Perf **`100`** (100–100), Mobile Perf **`96`** (92–99); `GlobeStage` `20,79 kB` (`three-vendor` isolado `2.048,37 kB` / `577,97 kB` gz) | LH ≥ 95, LCP ≤ 2,5 s, CLS ≤ 0,1 | Desktop **`+28 pts`** (`+38,9%`), Mobile **`+39 pts`** (`+68,4%`), chunk rota **`-99,0%`** | Automatizada (3× Desktop + 3× Mobile, mediana) | `lh-after/lh-*.json`; `vite build` | ⚠️ Parcial (aguarda revalidação Vercel pós-merge) | Pós-otimização medido em `vite preview` local; INP de campo não mensurado (sem RUM) |
| 5 | **Performance back-end (DB + API)** | `EXPLAIN ANALYZE` `exchange_rates`: `Seq Scan` `1.088,811 ms`; apenas cache L2 Redis | `Index Scan` **`1,477 ms`** (`ix_exchange_rates_base_ref_ingested_desc`); cache L1 (`IMemoryCache`, `30 s`) + L2 Redis | p95 < 500 ms, p99 < 1 s, `5xx < 0,1%` | DB **`-99,86%`** (`737×` mais rápido); `stress` aquecido `p95=25,46 ms`, `p99=44,43 ms`, `0` `5xx` | Automatizada (`EXPLAIN ANALYZE`, `k6 0.54.0`) | [performance-baseline.md](./performance-baseline.md) §9 | ✅ Atendida (lab local) | Não extrapolar para Azure F1; `load` a frio sem warmup teve 50 timeouts 10 s |
| 6 | **Acessibilidade** | LH A11y `100`; falha `label-content-name-mismatch` em logo, idioma e escala | LH A11y **`100`** em 6/6 medições; `label-content-name-mismatch` **`PASS` (`1`)** em 6/6 | LH A11y ≥ 95, WCAG 2.2 AA | Achado WCAG 2.5.3 zerado | Automatizada + testes unitários | `lh-after` (`lcnm=1`), `IndicatorLegend.test.tsx` | ✅ Atendida (automatizada) | Não substitui auditoria manual com leitores de tela (NVDA/VoiceOver) |
| 7 | **SEO** | LH SEO `100` (URL canônica `meridian-gfi.vercel.app`) | LH SEO **`100`** (6/6), `preconnect`/`dns-prefetch`, headers cache imutáveis em `vercel.json` | LH SEO ≥ 95 | Mantido em **`100`** | Automatizada | `lh-after`, `vercel.json`, `frontend/index.html` | ✅ Atendida | Efeito dos headers de cache medido apenas após deploy Vercel |
| 8 | **Cobertura de testes** | Vitest `163` testes; Backend UnitTests `82` (`21,55%` linhas / `33,47%` branches; `Application` `9,67%`) | Vitest **`172/172`** (`38` arq.) — **`84,37%`** stmts, **`71,63%`** branch, **`78,05%`** funcs, **`87,36%`** lines; Backend UnitTests **`99/99`** — **`27,19%`** linhas / **`39,66%`** branches (`Application` **`56,36%`** / **`39,93%`**, `Domain` **`79,39%`** / **`66,82%`**) | ≥ 90% linhas / ≥ 85% branches | UnitTests **`+5,64 pp`** linhas (**`+46,69 pp`** em `Application`); Vitest **`+9`** testes | Automatizada (Coverlet `6.0.4`, Vitest v8) | `coverage.cobertura.xml`, saída Vitest, Playwright `7 passed / 22 skipped` | ⚠️ Parcial | Abaixo da meta 90%/85%; `Aurora.Infrastructure` é exercitado por `IntegrationTests` (Testcontainers) no CI e não está somado no número local |
| 9 | **Segurança** | `npm audit`: 1 moderada; `dotnet`: 0 vuln.; sem Trivy/SBOM nem threat model formal | `npm audit`: **`0`**; `dotnet`: **`0`**; Gitleaks `178` commits **`0`** leaks; Trivy + CycloneDX SBOM (Actions fixadas por commit SHA); `USER 101` no `frontend/Dockerfile`; STRIDE threat model | 0 críticas/altas, 0 segredos, SBOM, threat model | `-100%` vuln. npm; pipeline DevSecOps ampliado | Automatizada + modelagem STRIDE | `.github/workflows/security.yml`, [threat-model.md](../security/threat-model.md), `trivy config` | ⚠️ Parcial | `Dependency Review` aguarda habilitação do *Dependency Graph* no GitHub (`403` no PR #40); sem WAF dedicado nem pentest manual de terceiros |
| 10 | **Escalabilidade** | Cache apenas L2 Redis; consulta `exchange_rates` em `Seq Scan`; rate limit distribuído em Redis | Cache L1/L2 com single-flight; índice composto PG; `stress` local **100 VUs**: **`9.165,87 req/s`** (`137.564` `HTTP 200`, `0` `429`, `0` `5xx`); `soak` 60s estável (`199,7 MiB`) | Sem vazamento, p95 < 500 ms, proteção stampede | Throughput quente elevado; zero vazamento em 60 s | Automatizada (`k6 0.54.0`, `docker stats`) | [performance-baseline.md](./performance-baseline.md) §9.3 | ✅ Atendida (lab local) | Azure F1 (1 GB RAM compartilhada, 60 min CPU/dia) limita escalabilidade real em produção |
| 11 | **Infraestrutura cloud** | Recursos criados via CLI imperativa, sem IaC versionada | `infra/azure/main.bicep` + `production.bicepparam` + README; job Bicep em `backend-ci.yml`; `what-if` validado (`0` deleções/substituições/SKUs pagos) | IaC reproduzível, custo R$ 0,00 | `100%` declarativo (excluindo segredos App Settings) | Automatizada (`az bicep build`, `what-if`, `az resource list`) | `infra/azure/`, isolamento `meridian-rg` verificado | ✅ Atendida | App Settings permanecem gerenciados fora do Bicep por segurança |
| 12 | **Disponibilidade operacional** | Runbooks implícitos em `cloud-production.md`; sem SLOs/RTO/RPO formalizados | `docs/operations/runbooks-and-dr.md` com avaliação de ingestão independente, SLOs ≠ SLA, RTO/RPO e 4 runbooks; restore drill verificado | DR documentado e testado, custo R$ 0,00 | Formalização completa | Revisão técnica + evidência de restore drill | [runbooks-and-dr.md](../operations/runbooks-and-dr.md) | ⚠️ Parcial (restrição F1) | Azure F1 suspende por inatividade; Functions/ACA Jobs descartados pelo risco de cobrança |
| 13 | **DevOps e CI/CD** | `frontend-ci`, `backend-ci`, `backend-deploy` (OIDC) e `security` (Gitleaks/CodeQL/npm) | Adicionados Coverlet em `backend-ci`, job Bicep e Trivy + CycloneDX SBOM; todas as Actions fixadas por SHA | Quality gates + OIDC + rastreabilidade | `+3` controles automatizados | Automatizada (GitHub Actions) | `.github/workflows/*.yml` | ✅ Atendida | `Dependency Review` aguarda habilitação do *Dependency Graph*; merge e release sob aprovação manual |
| 14 | **Observabilidade** | `/health/ready` retornava apenas `status`, `database`, `cache` | `/health/ready` enriquecido com `version="3.2.0"`, `l1Cache`, `providers { total, operational, degraded, restricted }` (compatível) + OTel `3.2.0` | Health enriquecido, logs JSON, OTel | Telemetria de prontidão expandida | Automatizada (`Program.cs`, testes) | `backend/src/Aurora.Api/Program.cs` | ✅ Atendida | Sem APM pago (Application Insights/Grafana Cloud) para respeitar R$ 0,00 |
| 15 | **Documentação** | Sem threat model, baseline 3.2.0, runbooks DR ou README de IaC | Criados `threat-model.md`, `runbooks-and-dr.md`, `infra/azure/README.md`, `engineering-excellence-baseline.md`; `performance-baseline.md` e `README.md` atualizados | Completa, verificável, sem segredos | `+4` documentos técnicos canônicos | Revisão editorial e técnica | `docs/`, `infra/azure/README.md`, `README.md` | ✅ Atendida | Mantida em português técnico objetivo |
| 16 | **Governança Git** | Branch `main` em `51807c3` (`v3.1.0`) | Branch `feat/engineering-excellence`, commits atômicos Conventional Commits em inglês, PR consolidado, checks obrigatórios, zero merge/tag sem aprovação | Histórico limpo, 0 leaks, PR revisável | 9 etapas rastreáveis por commit | Automatizada (`git log`, `gitleaks`, `gh pr checks`) | `feat/engineering-excellence` | ✅ Atendida | Aguarda revisão/aprovação expressa para merge e `v3.2.0` |

---

## 3. Core Web Vitals (Laboratório vs. Campo)

| Métrica | Baseline Live Vercel (Mediana 3×) | Pós-otimização Local `vite preview` (Mediana 3×) | Meta | Observação |
| :--- | ---: | ---: | ---: | :--- |
| **FCP** (Desktop / Mobile) | `435 ms` / `1.091 ms` | **`254 ms`** / **`953 ms`** | ≤ 1.800 ms | Laboratório |
| **LCP** (Desktop / Mobile) | `916 ms` / `3.692 ms` | **`458 ms`** / **`1.955 ms`** | ≤ 2.500 ms | Laboratório (pendente live Vercel pós-merge) |
| **TBT** (Desktop / Mobile) | `547 ms` / `3.082 ms` | **`0 ms`** / **`89 ms`** | ≤ 200 ms | Proxy laboratorial de responsividade |
| **CLS** (Desktop / Mobile) | `0,0228` / `0,0000` | **`0,0007`** / **`0,0000`** | ≤ 0,10 | Laboratório |
| **INP de campo** | Não disponível | Não disponível | ≤ 200 ms | Sem dados CrUX/RUM suficientes |

---

## 4. Limitações Remanescentes e Critério de Avaliação

1. **Cobertura global abaixo de 90%/85%:** o repositório atingiu `87,36%` de linhas (`71,63%` branches) no Vitest e `27,19%` de linhas (`39,66%` branches) no recorte **isolado** de `Aurora.UnitTests` (`Aurora.Application` subiu para `56,36%`, `Aurora.Domain` para `79,39%`). A cobertura combinada com `Aurora.IntegrationTests` (Testcontainers PostgreSQL + Redis) é executada no CI.
2. **Lighthouse pós-merge:** as pontuações `100` (desktop) e `96` (mobile) foram medidas localmente em `vite preview`; recomenda-se repetir 3× contra `https://meridian-gfi.vercel.app` após o merge para confirmar o efeito real de CDN/HTTP2/cache imutável e latência da API Azure.
3. **Cold start e limites gratuitos:** Azure App Service F1 (sem *Always On*, 60 min CPU/dia), Neon Free (*scale-to-zero*) e Upstash Free impõem limites incompatíveis com garantias formais de alta disponibilidade ou ingestão contínua garantida.
4. **Licenciamento de dados:** `coingecko`, `brapi`, `alpha-vantage` e `market-indices-licensed` permanecem tecnicamente bloqueados (`LicenseRestricted`); criptoativos utilizam Coin Metrics Community (`CC BY-NC 4.0`, uso não comercial).
