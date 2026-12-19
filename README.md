# 🌐 Meridian — Global Financial Intelligence

**Inteligência financeira global com proveniência oficial verificável.**

Plataforma **full stack pública de inteligência financeira, macroeconomia, câmbio, commodities, mercados e simuladores decimais**, desenvolvida com **React 19, TypeScript 5, Vite 8, Tailwind CSS 4, Three.js / Globe.gl, TradingView Lightweight Charts, ASP.NET Core 10 LTS (Monólito Modular), Entity Framework Core 10, PostgreSQL 17, Redis 7.4 e Docker Compose**.

> **Status operacional:** a última release estável publicada é a **v3.1.0** ([`v3.1.0`](https://github.com/felipe-frc/meridian/releases/tag/v3.1.0)), consolidando a identidade **Meridian**, o observatório 3D global (**Meridian Earth**), 22 provedores catalogados com governança de licenciamento, hardening HTTP/CSP e controles de privacidade LGPD. A plataforma está publicada em produção com custo recorrente **R$ 0,00** (front-end na **Vercel**, API `.NET 10` no **Azure App Service Linux F1** em Brazil South, **Neon PostgreSQL 18** Free e **Upstash Redis** Free TLS em São Paulo); a stack local também permanece operacional via **Docker Compose**.

📂 [Repositório](https://github.com/felipe-frc/meridian) • 🌐 [Front-end publicado](https://meridian-gfi.vercel.app/) • 🧪 [GitHub Actions](https://github.com/felipe-frc/meridian/actions) • 📦 [Releases](https://github.com/felipe-frc/meridian/releases)

[![CI (Front-end)](https://github.com/felipe-frc/meridian/actions/workflows/frontend-ci.yml/badge.svg)](https://github.com/felipe-frc/meridian/actions/workflows/frontend-ci.yml)
[![CI (Back-end & Containers)](https://github.com/felipe-frc/meridian/actions/workflows/backend-ci.yml/badge.svg)](https://github.com/felipe-frc/meridian/actions/workflows/backend-ci.yml)
[![Security](https://github.com/felipe-frc/meridian/actions/workflows/security.yml/badge.svg)](https://github.com/felipe-frc/meridian/actions/workflows/security.yml)
![React](https://img.shields.io/badge/React-19-20232A?logo=react&logoColor=61DAFB)
![TypeScript](https://img.shields.io/badge/TypeScript-5-3178C6?logo=typescript&logoColor=white)
![Vite](https://img.shields.io/badge/Vite-8-646CFF?logo=vite&logoColor=white)
![Tailwind CSS](https://img.shields.io/badge/Tailwind%20CSS-4-06B6D4?logo=tailwindcss&logoColor=white)
![ASP.NET Core](https://img.shields.io/badge/ASP.NET%20Core-10%20LTS-512BD4?logo=dotnet&logoColor=white)
![PostgreSQL](https://img.shields.io/badge/PostgreSQL-17-336791?logo=postgresql&logoColor=white)
![Redis](https://img.shields.io/badge/Redis-7.4-DC382D?logo=redis&logoColor=white)
![Docker](https://img.shields.io/badge/Docker-Compose-2496ED?logo=docker&logoColor=white)
![Playwright](https://img.shields.io/badge/Playwright-E2E-2EAD33?logo=playwright&logoColor=white)
![License](https://img.shields.io/badge/license-MIT-green)

---

## 🌐 Aplicação publicada

- **Front-end público (Vercel):** [meridian-gfi.vercel.app](https://meridian-gfi.vercel.app/) *(integrado à API pública em produção; `aurora-currency-converter.vercel.app` redireciona permanentemente com `308`)*
- **API pública (Azure App Service Free F1 — Brazil South):** [meridian-gfi-api.azurewebsites.net](https://meridian-gfi-api.azurewebsites.net) (`/health/live`, `/health/ready`, `/api/v1/*`)
- **Stack full stack local (Docker Compose):**
  - Front-end (Nginx): `http://localhost:3000`
  - API (`.NET 10`): `http://localhost:8080` (`/health/live`, `/health/ready`, `/api/v1/*`)

> Em produção gratuita, o Azure App Service F1 suspende por inatividade (sem *Always On*) e o Neon Free aplica *scale-to-zero*, podendo gerar cold start na primeira requisição após períodos ociosos. Consulte [`docs/architecture/cloud-production.md`](docs/architecture/cloud-production.md) para detalhes operacionais, limites e rollback.

---

## 📌 Sobre o projeto

O **Meridian** é uma plataforma pública de consulta, visualização e simulação financeira baseada exclusivamente em fontes oficiais e séries estatísticas com proveniência verificável — sem contas de usuário, sem cobrança, sem dados fabricados e sem interpolação artificial de lacunas.

Originalmente criado como um conversor de moedas client-side (**Aurora Currency Converter**, tags `v1.0.0` a `v2.4.1`), o projeto evoluiu nas pré-releases `v3.0.0-alpha.1` a `v3.0.0-beta.2` para um **monólito modular full stack** e consolidou-se como **Meridian — Global Financial Intelligence** na release `v3.0.0` (repositório `felipe-frc/meridian`). Os namespaces internos `Aurora.*` e identificadores de persistência permanecem preservados por compatibilidade.

### 🎯 O que este projeto demonstra

| Competência | Aplicação prática no projeto |
| :--- | :--- |
| **React 19 & TypeScript** | SPA modular com code splitting por rota, tipagem estrita, TanStack Query, Wouter e cliente HTTP validado (`platformApi.ts`) |
| **Visualização 3D & Gráficos** | Globo interativo (**Globe.gl / Three.js**) com texturas NASA Blue/Black Marble e gráficos temporais (**TradingView Lightweight Charts**) |
| **ASP.NET Core 10 & Arquitetura Modular** | Separação rígida entre `Aurora.Domain`, `Aurora.Application`, `Aurora.Infrastructure` e `Aurora.Api`, verificada via `NetArchTest` |
| **Precisão Financeira (`decimal` 128-bit)** | Cálculos decimais sem ponto flutuante binário (`IEEE 754`), arredondamento `ToEven` por `minorUnits` ISO 4217 e serialização numérica em strings |
| **PostgreSQL 17 & Redis 7.4** | Migrations versionadas em serviço dedicado (`migrator`), leases `pg_try_advisory_xact_lock`, cache single-flight e rate limiting Lua distribuído |
| **Governança de Dados & Licenciamento** | Catálogo de 22 provedores diferenciando `ConfigurationState` e `HealthStatus`, bloqueio técnico de APIs `LicenseRestricted` e atribuições oficiais |
| **Segurança & Privacidade (LGPD)** | Segredos fora do repositório via Windows DPAPI, CSP/HSTS, sanitização de logs e CSV, rotas `/privacy` e `/terms` e GA4 opcional com Consent Mode v2 |
| **Acessibilidade & i18n** | Interface bilíngue (`pt-BR`/`en-US`), temas claro/escuro, navegação por teclado no globo, fallback 2D SVG em perda de contexto WebGL e `prefers-reduced-motion` |
| **Qualidade & Performance** | Suítes Vitest, xUnit, ArchitectureTests, Testcontainers (CI), Playwright E2E e baseline de carga com Grafana k6 (`compose.scale.yaml`) |

---

## ⭐ Destaques técnicos

- **Engine financeira `decimal` 128-bit** em `Aurora.Domain`: conversões diretas, inversas e cruzadas, renda fixa lote a lote (`ACT/365F`), IR regressivo brasileiro (Lei nº 11.033/2004), IOF por lote (Decreto nº 6.306/2007), correção pelo IPCA oficial (BCB SGS `433`), equação exata de Fisher e compra internacional (Decreto nº 12.499/2025).
- **Governança explícita de 22 provedores:** `GET /api/v1/providers` separa estado de configuração (`Enabled`, `CredentialRequired`, `LicenseRestricted`, `Disabled`) de saúde operacional real (`Operational`, `PartiallyOperational`, `TemporarilyUnavailable`, `StaleData`), com data da última observação válida e frescor.
- **Leituras não bloqueantes e ingestão coordenada:** economia, commodities e observatório servem séries persistidas sem bloquear a requisição na atualização externa; workers de ingestão usam `pg_try_advisory_xact_lock` e upserts idempotentes.
- **Cache distribuído e rate limiting em Redis:** proteção contra *cache stampede* com single-flight e limitador atômico em Lua (`60 req/60s` por IP de conexão) compartilhado entre réplicas, com fallback automático para o limiter local em indisponibilidade do Redis.
- **Meridian Earth otimizado:** cena WebGL única reutilizada entre países e abas, zero requisições de rede durante hover, catálogo geográfico canônico compartilhado (`world-countries.json`), pausa ao sair da visualização, descarte de recursos GPU no unmount e recuperação de perda de contexto para mapa SVG acessível.
- **Proteção local de credenciais:** chaves gratuitas opcionais (EIA, BLS, BEA) permanecem fora do repositório no cofre Windows DPAPI (`scripts/Save-AuroraSecret.ps1`), sem jamais serem incorporadas em variáveis `VITE_*` ou imagens Docker.
- **Conformidade e privacidade proporcionais à arquitetura:** plataforma pública sem contas nem banco de dados pessoais; inclui rotas `/privacy` e `/terms`, limpeza imediata de chaves `localStorage` e integração GA4 desativada por padrão sob Google Consent Mode v2.

> *Os dados, gráficos, rankings e calculadoras do Meridian têm finalidade exclusivamente informativa, analítica e educacional. A plataforma não é instituição financeira autorizada, corretora ou consultoria de investimentos regulada pela CVM, e os controles técnicos implementados não substituem revisão jurídica formal ou auditoria de infraestrutura antes de operação comercial.*

---

## 🚀 Funcionalidades

| Módulo | Recursos implementados |
| :--- | :--- |
| 🌍 **Meridian Earth & Análise Mundial** | Globo 3D sobre 224 territórios (177 polígonos Natural Earth 1:110m), 8 camadas macroeconômicas, painel lateral por país, histórico anual do PIB e ranking Top 10 / distribuição regional sob demanda |
| 💱 **Câmbio (Currency Studio)** | Conversão decimal autoritativa, cesta multi-moedas em lote com recálculo local, taxa direta/inversa, histórico em dias úteis sem preenchimento artificial, gráfico SMA (7), favoritos e exportação CSV |
| 📊 **Macroeconomia** | 32 séries oficiais de Brasil, Estados Unidos e Zona do Euro (BCB SGS, IBGE SIDRA, BEA NIPA, BLS v2, BIS, ECB, Eurostat, World Bank), janelas adaptadas à periodicidade, painel de gráfico sticky e CSV |
| 🛢️ **Commodities** | 18 séries (EIA v2: WTI, Brent, Henry Hub, estoques `WCESTUS1`; BCB IC-Br em `pts`; World Bank Pink Sheet mensal), paginação histórica completa e distinção entre preço spot, estoque e índice |
| 📅 **Calendário Econômico** | Eventos oficiais consolidados de 6 fontes (IBGE, BCB Copom, BLS, BEA, Fed FOMC, BCE) com filtros por país, categoria, fonte e escopo, fuso horário e exportação CSV |
| 📈 **Mercados, Fundamentos & Cripto** | 11 criptoativos via Coin Metrics Community (`CC BY-NC 4.0`, histórico 30/90/365 dias), fundamentos CVM (`DFP/ITR`) e SEC EDGAR (`10-K/10-Q`), além de widgets TradingView *display-only* |
| 🧮 **Calculadoras Decimais** | 6 módulos auditáveis: Juros Compostos, Renda Fixa (CDB, LCI/LCA, Tesouro), Comparador de Investimentos, Inflação (IPCA real), Rentabilidade Real (Fisher) e Compra Internacional |
| 🔐 **Governança & Privacidade** | Página `/sources` com licenças e saúde em tempo real, `/privacy` (LGPD + limpeza de `localStorage`), `/terms` (aviso CVM), consentimento granular opcional e busca global de ativos e países |

### 🌍 Meridian Earth e Análise Mundial
- **8 camadas selecionáveis no globo:** PIB nominal, PIB per capita, crescimento anual do PIB, inflação, taxa de juros básica, desemprego, entrada de IDE e reservas internacionais (com escala âmbar real e cobertura explícita).
- **Painel panorâmico persistente:** abas *Visão Econômica*, *Mercados* (com centros financeiros reais, câmbio de referência ECB e widget TradingView verificado) e *Perfil do País* (fluxos externos e reservas sinalizadas como estoque).
- **Análise Mundial sob demanda:** Ranking Top 10 e distribuição regional calculados sobre a coorte anual de maior cobertura, sem extrapolar dados ausentes.

### 💱 Câmbio (Currency Studio)
- Conversão individual e em cesta multi-moedas via `POST /api/v1/convert` e `POST /api/v1/convert/batch` preservando os `minorUnits` ISO 4217 (ex.: `JPY = 0`).
- Séries históricas em **dias úteis** com contagem exata de observações (sem preencher finais de semana), média móvel simples `SMA (7)` e exportação `meridian-fx-*.csv` com sanitização contra *formula injection*.

### 📊 Macroeconomia, Commodities e Calendário Econômico
- **Macroeconomia (`/economics`):** 32 séries reais organizadas por país e categoria; janelas automáticas conforme a frequência (9 anos para anual/histórica, 5 anos para trimestral, 3 anos para diária/mensal) e gráfico fixado (`position: sticky`).
- **Commodities (`/commodities`):** paginação completa até `totalItems` (ex.: `515/515` observações diárias do petróleo Brent `EIA_BRENT_SPOT`), alinhando exatamente a última cotação exibida ao extremo direito do gráfico histórico.
- **Calendário (`/calendar`):** agenda consolidada em janela cronológica com separação entre divulgações passadas e futuras e exportação `meridian-economic-calendar-*.csv`.

### 📈 Mercados, Fundamentos Corporativos e Criptomoedas
- **Criptoativos (`/markets/crypto`):** dados programáticos diários (`1d UTC`) via **Coin Metrics Community API** (`PriceUSD`, `volume_reported_spot_usd_1d` e `CapMrktCurUSD` quando disponível; valores ausentes exibidos como `—`, nunca zero).
- **Ações BR e EUA (`/markets/br-equities`, `/markets/global-equities`):** cadastro deduplicado e demonstrações `DFP/ITR` da **CVM**; fundamentos XBRL `10-K/10-Q` da **SEC EDGAR** para emissores dos EUA.
- **Widgets TradingView:** exibidos exclusivamente para visualização conforme os termos do provedor, sinalizando claramente referências indicativas CFD (`FOREXCOM:SPX500`, `NSXUSD`, `DJI`, `UKXGBP`).

### 🧮 Calculadoras Financeiras Decimais
- Executadas no back-end em C# (`decimal` 128-bit) com gráficos de evolução por **meses decorridos** (`0..N`): juros compostos (aporte início/fim do mês), renda fixa por lotes reais com IR regressivo e IOF, comparador lado a lado (2 a 5 cenários), correção monetária mensal pelo IPCA oficial (rejeitando períodos incompletos com `400 incomplete_inflation_coverage`), rentabilidade real (Fisher) e compra internacional.

### 🌐 Experiência, Internacionalização e Privacidade
- Temas **claro e escuro** com superfícies institucionais sólidas, alternância instantânea **`pt-BR` / `en-US`**, favoritos persistidos localmente por categoria e exportações CSV padronizadas com prefixo `meridian-*`.
- Proveniência exibida em todos os módulos sem prefixos duplicados (`Fonte:` / `Source:`), além das páginas dedicadas `/sources`, `/privacy` e `/terms`.

---

## 📸 Interface

Todas as capturas abaixo foram geradas com **Playwright/Chromium diretamente contra a aplicação real** (`http://localhost:3000` conectada à API `.NET 10` em `http://localhost:8080`), usando dados oficiais persistidos — sem mocks, fixtures ou alterações de estado. Resoluções nativas: **`1440×900` (`@2x` → `2880×1800`)** no desktop e **`390×844` (`@2x` → `780×1688`)** no mobile.

### 🌍 Meridian Earth — Observatório Global (Desktop e Mobile)

Globo 3D interativo com camada de PIB nominal (World Bank), escala âmbar, barra de cotações TradingView e controles de camada, busca e câmera.

| Desktop (`1440×900`) | Mobile (`390×844`) |
| :---: | :---: |
| ![Meridian Earth Desktop](docs/images/meridian-earth-desktop.png) | ![Meridian Earth Mobile](docs/images/meridian-earth-mobile.png) |

### 🇧🇷 Painel Econômico por País e Histórico Anual (Desktop e Mobile)

Seleção de território (Brasil) com painel lateral persistente, indicador principal, histórico anual real de PIB e abas de economia, mercados e perfil externo.

| Desktop (`1440×900`) | Mobile (`390×844`) |
| :---: | :---: |
| ![Painel Econômico Brasil Desktop](docs/images/meridian-country-panel-desktop.png) | ![Painel Econômico Brasil Mobile](docs/images/meridian-country-panel-mobile.png) |

### 💱 Estúdio de Câmbio e Cesta Multi-Moedas (Desktop e Mobile)

Conversor decimal autoritativo com par único sincronizado, estatísticas em dias úteis, gráfico histórico, favoritos independentes e cesta multi-moedas.

| Desktop (`1440×900`) | Mobile (`390×844`) |
| :---: | :---: |
| ![Estúdio de Câmbio Desktop](docs/images/meridian-fx-desktop.png) | ![Estúdio de Câmbio Mobile](docs/images/meridian-fx-mobile.png) |

### 📊 Macroeconomia e Séries Históricas (Tema Escuro e Tema Claro)

PIB nominal dos EUA (BEA NIPA, 20 trimestres) distribuído por toda a largura do gráfico, painel `sticky`, barra de proveniência sanitizada e contraste nos dois temas.

| Tema Escuro (`1440×900`) | Tema Claro (`1440×900`) |
| :---: | :---: |
| ![Economia Tema Escuro](docs/images/meridian-economics-dark.png) | ![Economia Tema Claro](docs/images/meridian-economics-light.png) |

### 🛢️ Commodities Oficiais e Criptomoedas

Histórico diário completo do petróleo Brent (EIA v2, 515 observações paginadas) e tabela própria de 11 criptoativos (Coin Metrics Community, `CC BY-NC 4.0`).

| Commodities — Brent (`1440×900`) | Criptomoedas — Coin Metrics (`1440×900`) |
| :---: | :---: |
| ![Commodities Brent Desktop](docs/images/meridian-commodities-desktop.png) | ![Criptomoedas Desktop](docs/images/meridian-markets-crypto-desktop.png) |

### 📅 Calendário Econômico Internacional e Calculadoras Decimais

Agenda oficial consolidada (IBGE, Copom, BLS, BEA, FOMC e BCE) e simulação real de correção monetária pelo IPCA (R\$ 1.000 entre jan/2024 e dez/2025 → R\$ 1.093,02).

| Calendário Econômico (`1440×900`) | Calculadora IPCA (`1440×900`) |
| :---: | :---: |
| ![Calendário Econômico Desktop](docs/images/meridian-calendar-desktop.png) | ![Calculadora IPCA Desktop](docs/images/meridian-calculators-desktop.png) |

---

## 🛠️ Tecnologias

| Camada / Área | Tecnologia | Aplicação real no repositório |
| :--- | :--- | :--- |
| **Front-end Web** | React 19 + TypeScript 5 + Tailwind CSS 4 | `frontend/src/` — SPA modular, tipagem estrita, temas claro/escuro e i18n (`pt-BR`/`en-US`) |
| **Build & Bundling** | Vite 8 + Rolldown | `frontend/vite.config.ts` — code splitting por rota e chunk sob demanda para o globo 3D |
| **Estado, Rotas & Tabelas** | TanStack Query 5 + TanStack Table 9 + Wouter 3 + Zod 4 | Cache de requisições HTTP, roteamento leve SPA, tabelas e validação de payloads |
| **Visualização 3D & Gráficos** | Globe.gl + Three.js + TradingView Lightweight Charts 5 | `GlobeStage.tsx` (Meridian Earth) e `FinancialSeriesChart.tsx` (séries financeiras) |
| **Componentes & Ícones** | Radix UI (`Select`, `Slot`) + Sonner + Lucide React | Controles acessíveis, notificações toast e iconografia consistente |
| **Back-end** | ASP.NET Core 10 LTS (C#) | `backend/src/Aurora.Api` — API REST `/api/v1`, ProblemDetails RFC 9457, CSP, CORS e rate limiting |
| **Domínio & Casos de Uso** | .NET 10 Class Libraries | `Aurora.Domain` (engine decimal 128-bit) e `Aurora.Application` (casos de uso e catálogo Observatory) |
| **Persistência & ORM** | PostgreSQL 17 + EF Core 10 / Npgsql | Séries históricas, cotações, eventos, governança de provedores e leases de ingestão |
| **Cache & Concorrência** | Redis 7.4 (`StackExchange.Redis`) | Cache distribuído single-flight e rate limiting atômico em Lua com fallback local |
| **Resiliência & Observabilidade** | Polly + OpenTelemetry | Timeouts, retries, circuit breakers, traces e métricas (excluindo hosts com chaves em query) |
| **Containers & Servidor Web** | Docker Compose + Nginx 1.27 (unprivileged) | `compose.yaml`, `compose.scale.yaml`, `.dockerignore` e `frontend/nginx.conf` |
| **Qualidade & Segurança** | Vitest 4, Playwright, xUnit, FsCheck, NetArchTest, Testcontainers, k6, Gitleaks, CodeQL | Testes unitários, arquitetura, integração, E2E, carga e varredura de segredos |

---

## 🏗️ Arquitetura

```mermaid
flowchart LR
    Visitor["Visitante (Navegador)"] -->|"HTTP/HTTPS"| Frontend["SPA Meridian (React 19 / Nginx)"]
    Frontend -.->|"Widgets display-only"| TradingView["TradingView Embeds"]
    Frontend -.->|"Opt-in Consent Mode v2"| GA4["Google Analytics 4 (opcional)"]
    Frontend -->|"JSON /api/v1/*"| API["Aurora.Api (.NET 10 LTS)"]

    subgraph Backend ["Monólito Modular (.NET 10)"]
        API --> App["Aurora.Application (Casos de uso e ingestão)"]
        App --> Domain["Aurora.Domain (Engine decimal 128-bit)"]
        Infra["Aurora.Infrastructure (EF Core, Redis, HttpClients)"] --> App
        Infra --> Domain
        API --> Infra
    end

    Infra -->|"Npgsql (rede interna)"| PG[("PostgreSQL 17")]
    Infra -->|"StackExchange.Redis"| Redis[("Redis 7.4")]
    Infra -->|"Polly (Timeout/Retry/CB)"| Providers["Provedores Oficiais (BCB, IBGE, BEA, BLS, EIA, ECB, Eurostat, BIS, WB, CVM, SEC, Frankfurter, Coin Metrics)"]
```

### Camadas do Backend (`backend/src/`)

| Projeto | Responsabilidade |
| :--- | :--- |
| **`Aurora.Domain`** | Entidades, value objects ISO 4217 (`minorUnits`), `AssetIdentifier` e engine financeira `decimal` 128-bit sem dependências externas de framework |
| **`Aurora.Application`** | Casos de uso (câmbio, economia, commodities, calendário, mercados, fundamentos, calculadoras e observatório), catálogo canônico `world-countries.json` e contratos de portas |
| **`Aurora.Infrastructure`** | `AuroraDbContext` (PostgreSQL), `RedisFinancialCache`, provedores HTTP tipados resilientes (Polly), isolamento de chamadas externas para benchmarks e telemetria OpenTelemetry |
| **`Aurora.Api`** | Endpoints `/api/v1`, `/health/live`, `/health/ready`, RFC 9457 `ProblemDetails`, `CorrelationAndSecurityMiddleware` (CSP + `LogSanitizer`), CORS e rate limiting distribuído |

A matriz completa dos 22 provedores, regras de cache e licenciamento está documentada em [`docs/architecture/data-providers.md`](docs/architecture/data-providers.md).

### 📁 Estrutura do repositório

```text
meridian/
├── .github/workflows/                 # CI Front-end, Back-end/Containers e Security (Gitleaks, CodeQL, Audits)
├── backend/
│   ├── src/
│   │   ├── Aurora.Domain/             # Entidades, precisão decimal 128-bit e regras financeiras
│   │   ├── Aurora.Application/        # Casos de uso, coordenação e Data/world-countries.json
│   │   ├── Aurora.Infrastructure/     # Provedores HTTP, EF Core (PostgreSQL), Redis e OpenTelemetry
│   │   └── Aurora.Api/                # API REST /api/v1, ProblemDetails, segurança e rate limiting
│   ├── tests/                         # UnitTests, ArchitectureTests e IntegrationTests (Testcontainers)
│   └── AuroraFx.sln
├── frontend/
│   ├── e2e/                           # Suítes Playwright (determinística, observatory, design-system, fx-studio, live)
│   ├── public/                        # meridian.svg, texturas earth/*.webp, og-meridian.svg, robots.txt, sitemap.xml
│   ├── src/
│   │   ├── assets/                    # Bandeiras hampusborgos/country-flags e fontes Inter/Manrope (SIL OFL 1.1)
│   │   ├── components/                # Observatory (Meridian Earth), charts, currency, layout, privacy e widgets
│   │   ├── contexts/                  # Theme, Language e Consent (Consent Mode v2)
│   │   ├── i18n/                      # Traduções pt-BR e en-US
│   │   ├── pages/                     # Overview, FxStudio, Economics, Commodities, Calendar, Calculators, Markets, Favorites, Sources, Privacy, Terms, NotFound
│   │   ├── services/                  # platformApi.ts, exchangeService.ts e analytics.ts (GA4 opcional)
│   │   └── utils/                     # formatters, currencyCalculations, csvExport e seo.ts
│   ├── Dockerfile                     # Build multi-stage servido em nginx-unprivileged:1.27-alpine
│   └── nginx.conf                     # Security headers, CSP, cache imutável e fallback SPA
├── docs/
│   ├── adr/                           # Decisões arquiteturais (ADR 0001–0004)
│   ├── architecture/                  # Visão C4, contratos /api/v1, provedores, validação financeira e baseline k6
│   └── images/                        # Galeria oficial Meridian capturada via Playwright (12 PNGs @2x)
├── scripts/                           # Save-AuroraSecret.ps1 e Start-AuroraLocal.ps1 (Windows DPAPI)
├── tests/performance/                 # Script de carga Grafana k6 (aurora-load.js)
├── .dockerignore                      # Allowlist restritiva para build Docker com world-countries.json único
├── compose.yaml                       # Stack completa (postgres, redis, migrator, api, frontend)
├── compose.scale.yaml                 # Override horizontal local (2 réplicas da API)
├── vercel.json                        # Configuração Vercel com HSTS, CSP e rewrite SPA
├── CONTRIBUTING.md
├── SECURITY.md
└── LICENSE
```

---

## ✅ Qualidade e testes

### 📊 Última medição consolidada (`Engineering Excellence 3.2.0`)

Resultados verificados na branch `feat/engineering-excellence` (detalhes completos e limitações em [`docs/architecture/engineering-excellence-baseline.md`](docs/architecture/engineering-excellence-baseline.md)):

| Suíte | Comando verificado | Aprovados | Reprovados | Ignorados | Escopo e observações |
| :--- | :--- | ---: | ---: | ---: | :--- |
| **Vitest (Front-end)** | `npx vitest run --coverage --maxWorkers=2` | **176** | **0** | **0** | 39 arquivos; cobertura `All files`: `84,93%` stmts, `74,34%` branch, `79,08%` funcs, `88,05%` lines |
| **Backend Deduplicado (`Unit` ∪ `Integration`)** | `dotnet test backend/AuroraFx.sln --collect:"XPlat Code Coverage"` | **144** | **0** | **0** | `112` Unit + `29` Integration (Testcontainers) + `3` Architecture; **`77,07%` linhas / `49,70%` branches** (`Domain 85,55%`, `Infra 77,78%`, `App 73,38%`, `Api 71,32%`) |
| **Playwright E2E (stack local)** | `PLAYWRIGHT_BASE_URL=http://localhost:3000 npx playwright test` | **17** | **12** | **0** | `aurora` (`7/7`) e `fx-studio` (`3/3`) aprovados; `live-portal` / `observatory` / `design-system` afetados por limite `60/min` e timing SwiftShader (regressão `title` em `IndicatorLegend` corrigida) |
| **OWASP ZAP Baseline (isolado)** | `ghcr.io/zaproxy/zaproxy:stable zap-baseline.py` | **`0` FAIL** | **0** | **0** | `api`: `66 PASS / 2 WARN` (`CORP` corrigido); `frontend`: `63 PASS / 5 WARN` (`COOP`, `CORP` e `Permissions-Policy` aplicados) |
| **Lint, Type-check, Audit & Builds** | `npm run lint`, `type-check`, `audit`, `build`, `dotnet build -c Release` | **5/5** | **0** | **0** | `0` erros ESLint/TS/Roslyn `latest-recommended`; `0` vulnerabilidades npm e NuGet |
| **Varredura de Segredos** | `gitleaks detect --source . --no-banner` | **178+ commits** | **0** | **0** | Zero vazamentos de segredos detectados no histórico escaneado |

### ⚡ Desempenho (`EXPLAIN BUFFERS` & `k6`, laboratório local)

No ciclo documentado em [`docs/architecture/performance-baseline.md`](docs/architecture/performance-baseline.md) §10: com buffers aquecidos (`2.477` linhas), o índice composto `ix_exchange_rates_base_ref_ingested_desc` acelerou a consulta `USD` de `0,562 ms` para **`0,145 ms`** (**`3,88×`**, `-79,0%` planning) e reduziu em `-46,8%` os buffers lidos em `EUR`. Na suíte `k6` mista sem concorrência de builds: `cold` `100%` `HTTP 200` (`4.675,81 req/s`, `p95=4,65 ms`, `p99=6,35 ms`) e **`soak` de `15 min` (`900 s`)** com `217.908` reqs, `0` `429`/`5xx`/timeouts e memória estável (`114,6–127,9 MiB`).

> Testes de integração `.NET` (`Aurora.IntegrationTests` com PostgreSQL + Redis via Testcontainers) e auditoria online NuGet também executam no workflow remoto [`backend-ci.yml`](.github/workflows/backend-ci.yml).

---

## 🔐 Segurança

- **Segredos e credenciais:** chaves privadas (EIA, BLS, BEA e senha do PostgreSQL) ficam exclusivamente no servidor/DPAPI local (`%LOCALAPPDATA%\AuroraFX\Secrets`), jamais em variáveis `VITE_*`, arquivos versionados ou imagens Docker.
- **Security Headers & CSP:** `Content-Security-Policy` (`frame-ancestors 'none'`, `object-src 'none'`, `base-uri 'self'`), `X-Content-Type-Options: nosniff`, `X-Frame-Options: DENY`, `Referrer-Policy: strict-origin-when-cross-origin` e `Permissions-Policy` configurados em `frontend/nginx.conf` (`server_tokens off`), `vercel.json` (com `Strict-Transport-Security` em HTTPS) e `MiddlewareAndProblemDetails.cs`.
- **Proteção de API e infraestrutura:** Kestrel sem header `Server` e limite de corpo de `64 KB`; PostgreSQL e Redis isolados na rede interna `aurora_internal` (sem exposição ao host ou front-end); Redis efêmero (`--save "" --appendonly no`); CORS restrito; queries EF Core parametrizadas; `ProblemDetails` RFC 9457 sem vazamento de stack traces; `LogSanitizer` contra *log forging* e exclusão de traces nos hosts `api.eia.gov` e `apps.bea.gov`.
- **Exportação segura:** geração de CSV em `csvExport.ts` com neutralização de *formula injection* (`=`, `+`, `-`, `@`).
- **Automação de segurança:** `Gitleaks`, `CodeQL` (JS/TS e C#), `Trivy` (vulnerabilidades, misconfig e segredos), geração de **SBOM CycloneDX** (front-end e back-end), `Dependency Review`, `npm audit --audit-level=high`, auditoria NuGet transitiva e Dependabot configurados em `.github/workflows/`. Última auditoria local: **`0` vulnerabilidades** no `npm` e **`0` vulnerabilidades** no NuGet. Modelagem STRIDE completa em [`docs/security/threat-model.md`](docs/security/threat-model.md).

> **Infraestrutura pública concluída e pendências remanescentes:** HTTPS/TLS, `VITE_SITE_URL`, `VITE_PLATFORM_API_URL`, URLs absolutas de `sitemap.xml` / `robots.txt`, `ForwardedHeaders`, CORS restrito e deployment OIDC já estão ativos para `meridian-gfi.vercel.app` e `meridian-gfi-api.azurewebsites.net`. Permanecem pendentes apenas para eventual domínio próprio futuro: registros DNS (`MX`, `SPF`, `DKIM`, `DMARC`) e identificação definitiva do controlador/DPO na página `/privacy`.

---

## ♿ Acessibilidade

- Marcações semânticas (`header`, `nav`, `main`, `footer`, `role="tablist"`, `role="dialog"`, `aria-modal`, `role="alert"`, `role="status"`), `skip-link` funcional e `aria-current="page"`.
- Ícones decorativos marcados com `aria-hidden="true"`, gatilhos de menu/configurações com `aria-haspopup`/`aria-expanded`, e restauração de foco + tecla `Escape` no seletor de países, menus do cabeçalho e modal de privacidade.
- **Meridian Earth acessível:** combobox pesquisável por teclado cobrindo todos os 224 territórios (incluindo países pequenos sem polígono em 1:110m), respeitando `prefers-reduced-motion` e alternando para mapa SVG navegável por teclado em caso de perda de contexto WebGL.
- *Limitação metodológica:* validações automatizadas e por teclado não substituem uma auditoria assistiva manual completa com leitores de tela (NVDA/VoiceOver).

---

## 🔁 CI/CD e infraestrutura

- **[`frontend-ci.yml`](.github/workflows/frontend-ci.yml):** executa `npm ci`, `lint`, `type-check`, `test:coverage`, `build` e `playwright test` (Chromium) em Node.js 24.
- **[`backend-ci.yml`](.github/workflows/backend-ci.yml):** executa `dotnet restore`, build `Release`, suíte completa com coleta Coverlet (`XPlat Code Coverage`), auditoria NuGet, validação `docker compose config` + build das imagens `api`/`frontend` e validação IaC **`az bicep build` / `build-params`**.
- **[`backend-deploy.yml`](.github/workflows/backend-deploy.yml):** publica o back-end no Azure App Service (`meridian-gfi-api`) via autenticação **GitHub OIDC** somente após aprovação de `backend-ci.yml` em `main` (com etapa protegida `--migrate-only` quando `NEON_DIRECT_CONNECTION_STRING` está configurada, `workflow_dispatch` para rollback/redeploy e validação pós-deploy de `/health/live` e `/health/ready`).
- **[`security.yml`](.github/workflows/security.yml):** executa varredura `Gitleaks`, `npm audit --audit-level=high`, `Trivy` + geração de **SBOM CycloneDX** e análise estática `CodeQL` (JavaScript/TypeScript e C#), com Actions fixadas por commit SHA. *(O `Dependency Review` foi avaliado no PR #40 e aguarda habilitação do GitHub Dependency Graph em `Settings → Code security`.)*
- **Infraestrutura como Código (IaC):** [`infra/azure/main.bicep`](infra/azure/README.md) versiona os recursos gratuitos Azure (`meridian-plan` F1, `meridian-gfi-api`, `meridian-github-oidc` e RBAC restrito) sem sobrescrever segredos de App Settings. Runbooks e Disaster Recovery em [`docs/operations/runbooks-and-dr.md`](docs/operations/runbooks-and-dr.md).
- **Empacotamento Docker & Vercel:** `compose.yaml` orquestra `postgres`, `redis`, `migrator` (execução única), `api` e `frontend` compartilhando o catálogo canônico `world-countries.json` via `.dockerignore` restritivo na raiz. `vercel.json` configura build e headers de produção para o front-end estático.

---

## ⚙️ Como executar

### Pré-requisitos

- **Node.js 24+** e `npm 11+`
- **.NET SDK 10.0** (conforme `global.json`)
- **Docker Desktop** com Docker Compose v2
- **PowerShell** no Windows (para uso dos scripts locais com proteção DPAPI)

### 1. Stack completa via Docker Compose (recomendado)

```powershell
# Opcional: cadastrar chaves gratuitas (EIA, BLS, BEA) fora do repositório via Windows DPAPI
.\scripts\Save-AuroraSecret.ps1 -Provider EIA
.\scripts\Save-AuroraSecret.ps1 -Provider BLS
.\scripts\Save-AuroraSecret.ps1 -Provider BEA

# Subir PostgreSQL 17, Redis 7.4, Migrator, API (.NET 10) e Frontend (Nginx)
.\scripts\Start-AuroraLocal.ps1 -Build

# Opcional: modo com 2 réplicas da API (compose.scale.yaml)
.\scripts\Start-AuroraLocal.ps1 -Scale
```

Acessos locais:
- **Front-end:** `http://localhost:3000`
- **API:** `http://localhost:8080` (`/health/live`, `/health/ready`, `/api/v1/*`)

> Para execução fora dos scripts DPAPI (ex.: Linux/macOS), use [`.env.compose.example`](.env.compose.example) como referência para variáveis de ambiente locais não versionadas.

### 2. Desenvolvimento front-end isolado

```bash
cd frontend
cp .env.example .env.local   # Configure VITE_PLATFORM_API_URL (e opcionalmente VITE_GA4_MEASUREMENT_ID / VITE_SITE_URL)
npm ci
npm run dev
```

### Comandos disponíveis

| Objetivo | Comando |
| :--- | :--- |
| Lint front-end | `npm --prefix frontend run lint` |
| Type-check front-end | `npm --prefix frontend run type-check` |
| Build produção front-end | `npm --prefix frontend run build` |
| Testes unitários/integração (Vitest) | `npm --prefix frontend run test:run` |
| Cobertura front-end | `npm --prefix frontend run test:coverage` |
| E2E determinístico (Playwright) | `npm --prefix frontend exec playwright test` |
| Build solução back-end (Release) | `dotnet build backend/AuroraFx.sln -c Release` |
| Testes unitários `.NET` | `dotnet test backend/tests/Aurora.UnitTests/Aurora.UnitTests.csproj -c Release` |
| Testes de arquitetura `.NET` | `dotnet test backend/tests/Aurora.ArchitectureTests/Aurora.ArchitectureTests.csproj -c Release` |
| Varredura de segredos | `gitleaks detect --source . --no-banner` |

---

## 🧠 Decisões de desenvolvimento

| Decisão | Motivação técnica |
| :--- | :--- |
| **Monólito Modular (.NET 10)** | Separar regras de domínio, casos de uso e integrações HTTP/BD com baixa complexidade operacional e fronteiras auditadas por `NetArchTest` |
| **Aritmética `decimal` 128-bit + strings JSON** | Evitar erros de arredondamento binário (`IEEE 754`) em taxas diárias, lotes de renda fixa e conversões monetárias ISO 4217 |
| **Governança explícita de 22 provedores** | Garantir rastreabilidade jurídica e bloquear tecnicamente APIs sem licença de redistribuição pública (`LicenseRestricted`) |
| **Leituras persistidas + leases PostgreSQL** | Responder rápido via PostgreSQL/Redis sem bloquear requisições em APIs externas lentas e impedir ingestão duplicada entre réplicas |
| **Fonte única `world-countries.json` via `.dockerignore`** | Compartilhar o catálogo canônico entre back-end, front-end e testes sem duplicar dados no repositório |
| **LGPD sem contas + GA4 Consent Mode v2** | Minimizar superfície de dados pessoais e manter qualquer telemetria analítica opcional desligada até consentimento explícito |
| **Preservação de namespaces `Aurora.*`** | Evitar renomeações em massa desnecessárias em migrations, CI e histórico Git ao evoluir a marca pública para Meridian |

---

## 🧾 Histórico de versões e evolução

| Versão | Categoria | Destaque histórico |
| :--- | :--- | :--- |
| [**v3.0.0**](https://github.com/felipe-frc/meridian/releases/tag/v3.0.0) | 🌐 Release estável | Identidade Meridian, Meridian Earth refinado, paginação completa de commodities e FX, páginas LGPD (`/privacy`, `/terms`), Consent Mode v2, CSP/HSTS, SEO e galeria oficial |
| [**v3.0.0-beta.2**](https://github.com/felipe-frc/meridian/releases/tag/v3.0.0-beta.2) | 🚀 Pré-release | Homologação do portal financeiro, desempenho, escalabilidade horizontal local e resiliência operacional |
| [**v3.0.0-beta.1**](https://github.com/felipe-frc/meridian/releases/tag/v3.0.0-beta.1) | 🧪 Pré-release | Expansão dos módulos financeiros, governança de provedores e contratos `/api/v1` |
| [**v3.0.0-alpha.1**](https://github.com/felipe-frc/meridian/releases/tag/v3.0.0-alpha.1) | 🏗️ Alpha | Introdução do back-end `.NET 10`, PostgreSQL 17, Redis 7.4 e Docker Compose |
| [**v2.4.1**](https://github.com/felipe-frc/meridian/releases/tag/v2.4.1) | 🛠️ Manutenção | Ajuste de barra de rolagem no seletor de moedas e consolidação da geração v2 |
| [**v2.4.0**](https://github.com/felipe-frc/meridian/releases/tag/v2.4.0) | 🌎 Feature | Internacionalização completa `pt-BR`/`en-US` na interface de câmbio |
| [**v2.3.0**](https://github.com/felipe-frc/meridian/releases/tag/v2.3.0) | 🎨 Interface | Melhoria de contraste no tema claro |
| `v2.2.1` → `v1.0.0` | 🎉 Evolução base | Conversor inicial em React/TypeScript, favoritos, histórico local, testes automatizados e estrutura base |

📦 [Consultar histórico completo de releases no GitHub](https://github.com/felipe-frc/meridian/releases)

---

## 🔮 Melhorias futuras

- Publicação definitiva de dados do controlador/DPO e registros DNS (`MX`, `SPF`, `DKIM`, `DMARC`) caso um domínio próprio customizado seja adotado futuramente.
- Avaliação de upgrade para plano com *Always On* caso a plataforma passe a exigir SLA contínuo sem cold start.
- Revisão manual assistiva completa com leitores de tela (NVDA/VoiceOver) e benchmark dedicado de FPS do Meridian Earth em dispositivos móveis de entrada.
- Avaliação de feed comercial de criptoativos caso a plataforma passe a operar com finalidade comercial (substituindo a camada `CC BY-NC 4.0` da Coin Metrics Community).

---

## ⚠️ Observações e limitações

- **Disponibilidade externa:** séries de provedores públicos (ex.: `world-bank` e `ecb-data`, eventualmente em estado `Degraded`) podem apresentar latência, atrasos de publicação ou indisponibilidade temporária; o portal exibe o estado real sem fabricar valores.
- **Natureza das séries:** dados anuais, trimestrais, mensais e taxas diárias de referência (ECB/PTAX) não são cotações em tempo real. Índices **IC-Br** são apresentados em `pts`, nunca em moeda.
- **TradingView e CFDs:** widgets oficiais são *display-only*; referências `FOREXCOM:SPX500`, `NSXUSD`, `DJI` e `UKXGBP` são CFDs indicativos, distintos de índices oficiais de bolsa.
- **Licença não comercial de cripto:** a **Coin Metrics Community API** opera sob **CC BY-NC 4.0** (uso público educacional não comercial).
- **Provedores restritos:** `CoinGecko Demo`, `brapi.dev`, `Alpha Vantage` e feeds proprietários de bolsa permanecem bloqueados (`LicenseRestricted`).
- **Documentação complementar:** [`SECURITY.md`](SECURITY.md), [`CONTRIBUTING.md`](CONTRIBUTING.md), [`docs/architecture/overview.md`](docs/architecture/overview.md), [`docs/architecture/cloud-production.md`](docs/architecture/cloud-production.md), [`docs/architecture/engineering-excellence-baseline.md`](docs/architecture/engineering-excellence-baseline.md), [`docs/architecture/api-contracts.md`](docs/architecture/api-contracts.md), [`docs/architecture/data-providers.md`](docs/architecture/data-providers.md), [`docs/architecture/financial-validation-matrix.md`](docs/architecture/financial-validation-matrix.md), [`docs/architecture/performance-baseline.md`](docs/architecture/performance-baseline.md), [`docs/security/threat-model.md`](docs/security/threat-model.md), [`docs/operations/runbooks-and-dr.md`](docs/operations/runbooks-and-dr.md), [`infra/azure/README.md`](infra/azure/README.md) e [`docs/adr/`](docs/adr/).

---

## 📄 Licença

Este projeto está sob a licença **MIT**. Consulte o arquivo [`LICENSE`](LICENSE). Os dados financeiros e recursos visuais de terceiros permanecem sujeitos às respectivas licenças e atribuições listadas em `/sources` e [`docs/architecture/data-providers.md`](docs/architecture/data-providers.md).

---

## 👨🏻‍💻 Autor

**Marcos Felipe França**

[LinkedIn](https://www.linkedin.com/in/marcosfelipefrc) • [GitHub](https://github.com/felipe-frc)
