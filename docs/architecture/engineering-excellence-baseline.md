# Meridian — Engineering Excellence 3.2.0: Baseline e Matriz de Aceite (Hardening Final)

Este documento consolida a metodologia, o ambiente, as ferramentas, os resultados comparativos (**antes vs. depois**) nas **16 dimensões obrigatórias** e as limitações conhecidas do ciclo **Engineering Excellence 3.2.0** após o ciclo de **Final Hardening & Acceptance** (branch `feat/engineering-excellence`, PR `#40`, referência anterior `v3.1.0` / `main` `51807c3`).

> **Princípio de transparência metodológica:**
> - Medições de laboratório (**Lighthouse `vite preview`**, **k6 em Docker Desktop**, **Coverlet deduplicado local**, **OWASP ZAP em rede Docker isolada**) são explicitamente distinguidas de produção (**Vercel**, **Azure App Service Linux F1**, **Neon Free**, **Upstash Free**).
> - Nenhum atraso artificial de carregamento do globo 3D ou exclusão de arquivos de cobertura foi utilizado para inflar métricas.
> - **INP de campo (CrUX/RUM)** e **uptime histórico/SLA** não são declarados sem coleta real suficiente em produção.

---

## 1. Ambiente, Ferramentas e Versões

| Componente | Versão / Especificação |
| :--- | :--- |
| Host de laboratório | Windows, Intel Core i5-13420H (`8C/12T`), `15,67 GB` RAM, Docker Desktop `29.10.1` |
| Front-end | Node `v24.14.1`, npm `11.11.0`, React `19`, TypeScript `5`, Vite `8.4.0`, Tailwind CSS `4` |
| Back-end | `.NET SDK 10.0.404` (`net10.0`), ASP.NET Core 10 LTS, EF Core 10 / Npgsql |
| Dados & Cache (local / prod) | PostgreSQL `17-alpine` & Redis `7.4-alpine` / Neon PostgreSQL `18` Free & Upstash Redis Free TLS (`sa-east-1`) |
| Testes & Cobertura | Vitest `4.1.12` (v8), Playwright (Chromium), xUnit, NetArchTest, Coverlet `6.0.4` (união deduplicada) |
| Segurança & IaC | OWASP ZAP (`ghcr.io/zaproxy/zaproxy:stable`), Gitleaks, Trivy, CodeQL, Roslyn `latest-recommended`, Azure Bicep `0.50.24` |

---

## 2. Matriz Comparativa Obrigatória (16 Dimensões)

| # | Dimensão / Indicador | Resultado Anterior (`v3.1.0`) | Resultado Final (`feat/engineering-excellence`) | Meta | Variação | Metodologia | Evidência | Status | Limitações |
| :-: | :--- | :--- | :--- | :--- | :--- | :--- | :--- | :---: | :--- |
| 1 | **Arquitetura de software** | Monólito modular (`NetArchTest` 3/3) | Preservado (`3/3`) + `.editorconfig` + IaC Bicep | Clean Arch sem regressões | Estável | Automatizada | `Aurora.ArchitectureTests`, `main.bicep` | ✅ Atendida | Sem microserviços por escolha deliberada |
| 2 | **Engenharia de software** | 3 arq. UI mortos; sem Roslyn `latest-recommended` | 3 arq. removidos; 10 achados Roslyn corrigidos | `0` erros build/lint | `-100%` warnings Roslyn | Automatizada | `dotnet build -c Release` (`0 W / 0 E`) | ✅ Atendida | Duplicação % não medida por ferramenta dedicada |
| 3 | **Qualidade de código** | `semver` moderada; `.ToLower().Contains` | `0` vuln. npm; `EF.Functions.ILike` com escape | `0` erros lint/críticos | `-100%` vuln. npm | Automatizada | `npm audit`, `eslint`, `tsc --noEmit` | ✅ Atendida | Regras estilísticas em `backend/.editorconfig` |
| 4 | **Performance front-end (equivalente)** | `vite preview` — Desktop **`95`** `[92–96]`, Mobile **`61`** `[59–65]` | `vite preview` (sem atraso artificial) — Desktop **`91`** `[89–93]`, Mobile **`60`** `[57–63]`; `three-vendor` isolado (`2.048,37 kB` / `577,97 kB` gz) | LH ≥ 95, LCP ≤ 2,5 s | `-4 pts` (D) / `-1 pt` (M) frio; cache imutável 1 ano | Automatizada (3× D + 3× M idênticos) | `lh-eq/v310` vs `lh-eq/v320`, `measure-globe.mjs` | ⚠️ Parcial | Frio 3D WebGL pesa no mobile; Vercel Preview protegido por SSO (`302`); sem INP de campo |
| 5 | **Performance back-end (DB + API)** | `warm-buffer` `USD` `Seq Scan` `0,562 ms` | `Index Scan` **`0,145 ms`** (`-74,2%`); `k6` mix `100%` `200` (`p95=4,65 ms`, `p99=6,35 ms`) | p95 < 500 ms, p99 < 1 s, `5xx < 0,1%` | **`3,88×`** mais rápido (DB warm); `-46,8%` buffers (`EUR`) | Automatizada (`EXPLAIN BUFFERS`, `k6 0.54.0`) | [performance-baseline.md](./performance-baseline.md) §10 | ✅ Atendida (lab) | Corrige medição fria anterior (`737×`); não extrapolar para Azure F1 |
| 6 | **Acessibilidade** | LH A11y `100`, `lcnm=0` (**FAIL** em 6/6) | LH A11y **`100`**, `label-content-name-mismatch` **`1` (PASS em 6/6)** | LH A11y ≥ 95, WCAG 2.2 AA | Achado WCAG 2.5.3 zerado | Automatizada | `lh-eq/v320`, `IndicatorLegend.test.tsx` | ✅ Atendida (auto) | Não substitui revisão manual com NVDA/VoiceOver |
| 7 | **SEO** | LH SEO `100` | LH SEO **`100`** (6/6) + `preconnect` + cache | LH SEO ≥ 95 | Mantido em `100` | Automatizada | `lh-eq/v320`, `vercel.json` | ✅ Atendida | Efeito CDN medido após deploy Vercel |
| 8 | **Cobertura de testes** | Vitest `163`; UnitTests `82` | Vitest **`176/176`** (`88,05%` L / `74,34%` B); Backend deduplicado **`144/144`** (**`77,07%` L / `49,70%` B**: `Domain 85,55%`, `Infra 77,78%`, `App 73,38%`, `Api 71,32%`) | ≥ 90% L / ≥ 85% B | `+13` Vitest; `+62` backend (incl. `29` Testcontainers) | Automatizada (Coverlet deduplicado, Vitest v8) | `cov-consolidated-final`, Vitest | ⚠️ Parcial | Abaixo de `90%/85%` (sem exclusões artificiais de Migrations/DTOs); Playwright `17/29` sob `60/min` e SwiftShader |
| 9 | **Segurança** | `1` mod npm; sem ZAP/Trivy/SBOM/STRIDE | `0` vuln. npm/NuGet/Trivy; Gitleaks `0`; **OWASP ZAP `0` FAIL** (`api 66 PASS`, `frontend 63 PASS`); `CORP`/`COOP`/`Permissions-Policy`; `/health/ready` mínimo; `USER 101`; STRIDE | `0` críticas/altas, ZAP sem FAIL, SBOM | Hardening completo | Automatizada (ZAP, Trivy, CodeQL, Gitleaks) | [threat-model.md](../security/threat-model.md) §6 | ⚠️ Parcial | *GitHub Dependency Graph* e *Dependabot* desabilitados no repo (`404`); sem WAF/pentest |
| 10 | **Escalabilidade** | Cache apenas L2; sem soak 15 min | L1/L2 stampede testado (32× → 1); **soak 15 min (`217.908` reqs, `0` `429`/`5xx`/timeout)**, API mem estável (`114,6–127,9 MiB`), Redis `2,02→1,99M`, PG `1/1–2` | Sem vazamento, p95 < 500 ms | Estável em `900 s` | Automatizada (`k6`, `docker stats`) | [performance-baseline.md](./performance-baseline.md) §10 | ✅ Atendida (lab) | Azure F1 (`1 GB` RAM, `60 min CPU/dia`) limita produção |
| 11 | **Infraestrutura cloud** | CLI imperativa sem IaC | `infra/azure/main.bicep` + `production.bicepparam` + validação CI + `what-if` `Succeeded`; drill migration `Up/Down` (`202,2`/`149,7 ms`) | IaC reproduzível, R$ 0,00 | `100%` declarativo + rollback validado | Automatizada (`bicep`, `what-if`, `pg_restore`) | `infra/azure/`, [runbooks-and-dr.md](../operations/runbooks-and-dr.md) | ✅ Atendida | App Settings fora do Bicep por segurança |
| 12 | **Disponibilidade operacional** | Runbooks implícitos | SLOs ≠ SLA, RTO/RPO, 4 runbooks, avaliação GitHub Actions `cron`, custo Redis (`500k` cmds/mês) | DR documentado, R$ 0,00 | Formalizado | Revisão + restore/migration drill | [runbooks-and-dr.md](../operations/runbooks-and-dr.md) | ⚠️ Parcial | F1 suspende; ingestão externa requer decisão sobre GitHub Secrets |
| 13 | **DevOps e CI/CD** | CI básico + deploy OIDC | +Coverlet, +Bicep, +Trivy/SBOM, +etapa `--migrate-only` protegida em `backend-deploy.yml` (Actions SHA-pinned) | Quality gates + OIDC | `+4` controles CI/CD | Automatizada (GHA) | PR `#40` | ✅ Atendida | Merge e release sob aprovação manual |
| 14 | **Observabilidade** | `/health/ready` básico | `/health/ready` mínimo não-revelador (`status`, `database`, `cache`) + OTel `3.2.0` | Health seguro + OTel | Superfície de exposição reduzida | Automatizada | `Program.cs`, `FinancialPlatformIntegrationTests` | ✅ Atendida | Sem APM pago (meta R$ 0,00) |
| 15 | **Documentação** | Sem STRIDE/DR/Bicep/baseline | 4 docs técnicos atualizados com todas as evidências e correções honestas | Completa e verificável | Consolidada | Revisão técnica | `docs/`, `README.md` | ✅ Atendida | Em `pt-BR` técnico |
| 16 | **Governança Git** | `main` em `51807c3` | Branch `feat/engineering-excellence`, commits atômicos, PR `#40` único | Histórico limpo, 0 leaks | Rastreável | Automatizada (`git`, `gitleaks`, `gh`) | PR `#40` | ✅ Atendida | Sem merge/tag/release sem aprovação |

---

## 3. Desempenho Interativo do Meridian Earth (`measure-globe.mjs`)

> Executado em Chromium headless (`ANGLE SwiftShader` — WebGL por software, **não** representa GPU dedicada física).

- **`three-vendor-DhIVClWV.js`:** `258,7 ms` (`2.048.673 B` local sem gzip; `577,97 kB` gzipped em produção).
- **`GlobeStage-BH86SLPj.js`:** `38,2 ms` (`21.093 B`).
- **Tempo até primeira renderização (fallback/glifo inicial antes de canvas WebGL):** `1.103 ms`.
- **FPS médio (SwiftShader software):** `5,22 FPS` ocioso (`p95 = 333,2 ms`) e `5,09 FPS` durante *drag + zoom* (`p95 = 216,7 ms`).
- **JS Heap:** `65,94 MB → 84,03 MB` após troca de camada (`gdp → inflation`).
- **Erros de console / página:** `0 / 0`.

---

## 4. Limitações Remanescentes

1. Cobertura consolidada (`77,07% L / 49,70% B` back-end deduplicado sem exclusões; `88,05% L / 74,34% B` Vitest) abaixo da meta aspiracional `90% / 85%`.
2. **Lighthouse equivalente sem atrasos artificiais:** desktop **`91`** (vs `95` na `v3.1.0`) e mobile **`60`** (vs `61` na `v3.1.0`), refletindo o custo real de primeira carga do globo 3D sem GPU; visitas subsequentes aproveitam cache imutável de 1 ano em `three-vendor`. Vercel Preview do PR `#40` é protegido por SSO (`HTTP 302`).
3. **Playwright 29 specs:** `17` passaram / `12` falharam na execução conjunta sob limite padrão `60 req/min` e SwiftShader (`design-system` timeout `180 s`; `live-portal` rate limit + violação strict-mode em IPCA; `observatory` timing de `5 s` + regressão real de `title` em `IndicatorLegend.tsx`, já corrigida em `e7431dd`).
4. **GitHub Dependency Graph / Dependabot:** desabilitados nas configurações do repositório (`404` / `disabled`); dependem de habilitação manual do proprietário em `Settings → Code security`.
5. **Infraestrutura gratuita:** Azure F1 (`1 GB` RAM, `60 min CPU/dia`, sem *Always On*), Neon Free (*scale-to-zero*) e Upstash Free (`500k` cmds/mês ≈ `15k req/dia` com 1 `EVAL` Lua/req).
