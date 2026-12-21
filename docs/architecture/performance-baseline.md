# Meridian (Aurora FX 3.0) — Performance, Scalability, Resilience & Operational Security Report (Etapa 04)

Este documento registra a baseline técnica, metodologia reproduzível de testes de carga (`k6`), otimizações aplicadas (Back-end `.NET 10`, PostgreSQL 17, Redis 7.4 e Front-end React 19 / Vite 8), escalabilidade horizontal (`1` vs. `2` instâncias da API), resiliência operacional, observabilidade e segurança operacional homologados na Etapa 04.

> **Aviso metodológico:** todas as medições foram executadas em ambiente local controlado (Docker Desktop + WSL 2 em host único). Os resultados representam capacidade **comprovada localmente em laboratório**, não garantias de SLA em produção distribuída na nuvem.

---

## 1. Ambiente Testado e Recursos Disponíveis

- **Host:** 13th Gen Intel Core i5-13420H (`8C/12T`), `15,67 GB` RAM, Windows.
- **Docker Desktop:** Server `29.10.1` (`12` vCPUs, `7,593 GiB` RAM disponíveis aos containers).
- **Stack:** `.NET SDK 10.0.404`, `Node v24.14.1`, `npm 11.11.0`, `PostgreSQL 17-alpine`, `Redis 7.4-alpine`, `Nginx 1.27-alpine` (unprivileged), `Grafana k6 0.54.0` (`grafana/k6:0.54.0`).
- **Volume de dados preservado (`aurora_postgres_data`):** `297` taxas de câmbio, `1.563` indicadores econômicos, `1.610` observações de commodities, `71` eventos de calendário, `24` moedas, `11` snapshots Coin Metrics (`0` CoinGecko).

---

## 2. Metodologia de Testes de Carga (`tests/performance/aurora-load.js`)

A suíte consolidada em [aurora-load.js](../../tests/performance/aurora-load.js) atinge **exclusivamente** instâncias locais da API (`BASE_URLS=http://api:8080` ou `http://api:8080,http://api-2:8080` na rede interna `aurora-fx_aurora_internal`), com **zero tráfego enviado a provedores externos**:

- **Isolamento de fontes externas na camada de transporte:** além de `AURORA_INGESTION_ENABLED=false`, os benchmarks operam com `AURORA_EXTERNAL_PROVIDERS_DISABLED=true`, ativando `ExternalCallIsolationHandler` nos `HttpClient`s de provedores para bloquear qualquer chamada de saída mesmo em cache misses (verificado por sonda em intervalo não cacheado: `history_len=0`, zero sockets externos abertos, zero `5xx`).
- **Diferenciação explícita entre capacidade interna e rate limiting padrão:**
  - **Rate limiting padrão (`SCENARIO=ratelimit`):** `5 VUs`, `80` iterações compartilhadas, `RateLimiting__PermitLimit=60` / `60s`. Valida que o limitador distribuído em Redis aceita exatamente `60` requisições (`HTTP 200`) e rejeita `20` com `HTTP 429` + `Retry-After` mesmo distribuídas entre `api` e `api-2`.
  - **Capacidade interna isolada (`SCENARIO=full`, duração total `115 s` + graceful stop):**
    - `smoke_warmup`: `2 VUs` por `10 s` (`0–10 s`).
    - `progressive_and_sustained`: ramp `5 → 15 → 25 VUs` (`35 s`) + **carga sustentada `25 VUs` por `30 s`** (`10–75 s`).
    - `controlled_stress_spike_recovery`: stress `50 VUs` (`15 s`) → pico `75 VUs` (`10 s`) → recuperação `10 VUs` (`15 s`) (`75–115 s`).
    - `AURORA_RATE_LIMIT_PERMIT=500000` (mantendo o middleware de rate limiting ativo em Redis + fallback local sem cortes artificiais durante o teste de capacidade interna).
- **Throughput ≠ usuários simultâneos:** a carga sustentada validada é de `25 VUs` (com pico validado de `75 VUs` em `0%` de erros), gerando ~`1.292 req/s` no benchmark final de uma instância porque cada VU executa um lote de 16 endpoints por iteração com `sleep(0.25s)`.

### Comandos Reproduzíveis

```powershell
# 1. Rate limiting distribuído padrão (60 req/60s) em 2 instâncias (api + api-2)
.\scripts\Start-AuroraLocal.ps1 -Scale
docker run --rm --network aurora-fx_aurora_internal `
  -v "${PWD}\tests\performance:/scripts:ro" `
  -e BASE_URLS=http://api:8080,http://api-2:8080 -e SCENARIO=ratelimit `
  grafana/k6:0.54.0 run /scripts/aurora-load.js

# 2. Benchmark isolado de capacidade interna (1 vs. 2 instâncias, zero chamadas externas)
$env:AURORA_RATE_LIMIT_PERMIT = "500000"
$env:AURORA_INGESTION_ENABLED = "false"
$env:AURORA_EXTERNAL_PROVIDERS_DISABLED = "true"
.\scripts\Start-AuroraLocal.ps1 -Scale

# 1 instância
docker run --rm --network aurora-fx_aurora_internal `
  -v "${PWD}\tests\performance:/scripts:ro" `
  -e BASE_URLS=http://api:8080 -e SCENARIO=full `
  grafana/k6:0.54.0 run /scripts/aurora-load.js

# 2 instâncias
docker run --rm --network aurora-fx_aurora_internal `
  -v "${PWD}\tests\performance:/scripts:ro" `
  -e BASE_URLS=http://api:8080,http://api-2:8080 -e SCENARIO=full `
  grafana/k6:0.54.0 run /scripts/aurora-load.js

# 3. Restaurar stack padrão (1 instância, 60 req/60s, ingestão ativa, provedores externos normais)
docker rm -f aurora-fx-api-2-1
Remove-Item Env:AURORA_RATE_LIMIT_PERMIT, Env:AURORA_INGESTION_ENABLED, Env:AURORA_EXTERNAL_PROVIDERS_DISABLED
.\scripts\Start-AuroraLocal.ps1
```

---

## 3. Resultado Comparativo Consolidado (`SCENARIO=full`, 1 instância)

> **Nota de comparabilidade:** nos ensaios iniciais da Etapa 04 (`AURORA_RATE_LIMIT_PERMIT=100000`), respostas `HTTP 429` ocorridas na segunda janela de 60 s não reprovavam o cenário geral. Após a correção em `aurora-load.js` (`aurora_http_429_unexpected == 0` e contagem explícita de `aurora_successful_reqs`), as execuções finais abaixo foram homologadas sob `AURORA_RATE_LIMIT_PERMIT=500000` com `0` HTTP `429` inesperados, `0` HTTP `5xx` e `100,00%` de checks financeiros. A reprovação automática sob throttling inesperado foi comprovada em teste controlado (`SCENARIO=smoke` contra `60/60s`: `exit code 99`, `aurora_unexpected_error_rate = 96,46%`, `checks = 3,53%`).

| Métrica | Beta 1 Original | Prompt 01 | Resultado Final Corrigido (Redis RL único + Isolamento) | Variação vs. Beta 1 | Estado |
| :--- | ---: | ---: | ---: | ---: | :---: |
| **Throughput Total (`http_reqs/s`)** | `1.139,43 req/s` (`139.212` reqs) | `1.301,13 req/s` (`153.228` reqs) | `1.292,06 req/s` (`150.764` reqs) | `+13,4%` descritivo (não equivalente) | APROVADO no cenário final |
| **Throughput Bem-Sucedido (`aurora_successful_reqs/s`)** | n/d (métrica adicionada na PR #26) | n/d | `1.291,96 req/s` (`150.752` reqs) | — | APROVADO |
| **Latência Global `p50`** | `4,71 ms` | `2,91 ms` | `3,17 ms` | **`-32,7%`** | APROVADO |
| **Latência Global `p95`** | `17,65 ms` | `12,54 ms` | `13,04 ms` | **`-26,1%`** | APROVADO |
| **Latência Global `p99`** | `27,28 ms` | `19,46 ms` | `20,23 ms` | **`-25,8%`** | APROVADO |
| **Latência Máxima (`max`)** | `2.510 ms` | `1.330 ms` | `809,50 ms` | **`-67,7%`** | APROVADO |
| **Câmbio / Conversão (`p95`)** | `13,62 ms` | `9,67 ms` | `10,82 ms` | **`-20,6%`** | APROVADO |
| **Catálogos (`p95`)** | `14,07 ms` | `8,35 ms` | `9,41 ms` | **`-33,1%`** | APROVADO |
| **Séries Históricas (`p95`)** | `17,26 ms` | `14,04 ms` | `13,70 ms` | **`-20,6%`** | APROVADO |
| **Calculadoras Decimais (`p95`)** | `13,77 ms` | `12,34 ms` | `12,47 ms` | **`-9,4%`** | APROVADO |
| **Governança `/providers` (`p95`)** | `21,22 ms` | `4,47 ms` | `6,57 ms` | **`-69,0%`** | APROVADO |
| **Busca Global `/assets/search` (`p95`)** | `30,70 ms` | `21,46 ms` | `23,11 ms` | **`-24,7%`** | APROVADO |
| **HTTP `429` Inesperados / HTTP `5xx`** | `4.458` (cap 100k) / `0` | n/a / `0` | **`0` / `0`** (`0,00%` erros) | `0` | APROVADO |
| **Checks Semânticos Financeiros** | `100%` (`134.742`) | `100%` (`142.512`) | `100%` (`150.752/150.752`) | Mantido (`100%`) | APROVADO |
| **PostgreSQL Seq Scans sob carga** | `+83.922` | `+23` | `+23` (cacheado) | **`-99,97%`** | APROVADO |
| **Memória API (`média / pico`)** | `229,8 MiB` (pós) | `157,0 MiB` (pós) | `121,8 MiB` / `145,3 MiB` | **`-36,8%`** (pico) | APROVADO |
| **CPU API (`média / pico`, 12 vCPU)** | n/a | n/a | `219,8%` / `445,7%` | Estável | APROVADO |
| **Bundle JS inicial (`index.js`)** | `712,82 kB` (`215,71 kB` gz) | `76,74 kB` (`23,78 kB` gz) | `76,81 kB` (`23,81 kB` gz) | **`-89,2%`** | APROVADO |
| **Front-end `/` `CLS` (lab)** | `0,6992` | `0,1300` | **`0,0408`** | **`-94,2%`** | APROVADO (`<= 0,10`) |
| **Demais 5 rotas `CLS` (lab)** | `0,3695–0,6510` | `0,0033–0,0674` | **`0,0023–0,0710`** | **`-80,8%` a `-99,6%`** | APROVADO (`<= 0,10`) |

---

## 4. Escalabilidade Horizontal (`1` vs. `2` Instâncias da API)

Executado sob configuração idêntica (`SCENARIO=full`, `2→25→50→75→10 VUs`, `115 s`, `AURORA_RATE_LIMIT_PERMIT=500000`, `AURORA_INGESTION_ENABLED=false`, `AURORA_EXTERNAL_PROVIDERS_DISABLED=true`, `Maximum Pool Size=30` por instância):

| Métrica | 1 Instância (`api-1`) | 2 Instâncias (`api-1` + `api-2`) | Variação / Observação |
| :--- | ---: | ---: | :--- |
| **VUs (sustentado / pico)** | `25` / `75` | `25` / `75` | Perfil idêntico |
| **Throughput total (`http_reqs/s`)** | `1.292,06 req/s` (`150.764` reqs) | `1.229,54 req/s` (`143.720` reqs) | `0,95x` (carga closed-loop VU-paced em host único compartilhado) |
| **Throughput bem-sucedido (`aurora_successful_reqs/s`)** | `1.291,96 req/s` (`150.752` reqs) | `1.229,33 req/s` (`143.696` reqs) | `100,00%` checks financeiros válidos |
| **Throughput por instância** | `1.292,06 req/s` | `~614,77 req/s` cada | Balanceamento 50/50 round-robin |
| **Latência `p50` / `p95` / `p99`** | `3,17` / `13,04` / `20,23 ms` | `3,78` / `15,91` / `26,29 ms` | `+2,87 ms` em `p95` (contenção de CPU/rede no mesmo host) |
| **HTTP `429` inesperados / HTTP `5xx`** | `0` / `0` | `0` / `0` | `0,00%` erros inesperados |
| **CPU por instância (`média / pico`)** | `219,8%` / `445,70%` | `api-1`: `126,8%` / `260,09%`<br>`api-2`: `127,8%` / `235,71%` | **Redução de `-41,6%` a `-47,1%` no pico de CPU por réplica** |
| **Memória por instância (`média / pico`)** | `121,8` / `145,3 MiB` | `api-1`: `122,3` / `129,1 MiB`<br>`api-2`: `126,6` / `162,6 MiB` | Sem OOM ou crescimento descontrolado |
| **Conexões PostgreSQL (pico)** | `18` | `34` | Abaixo do teto combinado (`60`) e de `max_connections` (`100`) |
| **Redis evictions / eficiência** | `0` evictions | `0` evictions | Cache e rate-limit compartilhados entre réplicas |
| **Failover de réplica (`stop api-2`)** | — | `5/5` HTTP `200` contínuos em `api-1` | Zero interrupção na instância remanescente |

### Coordenação entre Instâncias

- **Ingestão agendada:** exclusão mútua distribuída via `pg_try_advisory_xact_lock(hashtext(jobKey))` em `EfFinancialDataStore.TryExecuteWithIngestionLeaseAsync`, complementada por janela de cooldown de `2 min` sobre `ingestion_runs` (`Status='Succeeded'`) para impedir reexecução consecutiva entre réplicas com timers defasados; upserts idempotentes protegidos por índices únicos (garantia de exclusão concorrente + processamento idempotente, não *exactly-once* estrito).
- **Migrations:** executadas uma única vez pelo serviço dedicado `migrator` (`--migrate-only`, `restart: "no"`) antes da subida das réplicas da API (`condition: service_completed_successfully`).
- **Rate limiting distribuído (autoridade única):** middleware atômico em Redis (`INCR` + `EXPIRE` via Lua) particionado exclusivamente por `Connection.RemoteIpAddress` (ignora `X-Forwarded-For` não confiável), validado com `60` HTTP `200` + `20` HTTP `429` esperados (`0` inesperados) em 80 requisições divididas entre `api-1` e `api-2`. Quando Redis avalia e admite a requisição, a política local `PublicApi` aplica `GetNoLimiter` (evitando dupla contagem e `429` indevidos em transições de janela). Exclusivamente em falha/indisponibilidade do Redis, o `UseRateLimiter()` local assume como fallback (`60/60s` por instância) — **limitação conhecida:** durante uma indisponibilidade do Redis em topologia com `N` réplicas, cada réplica impõe `60 req/60s` de forma independente (teto efetivo temporário de até `N × 60 req/60s` até a reconexão do Redis).
- **Governança de provedores:** snapshot de evidências persistidas no PostgreSQL cacheado por `30 s` por instância (consistência eventual ≤ `30 s` entre réplicas).

---

## 5. Resiliência Operacional (Fase 4.7)

| Cenário | Comportamento Validado | Recuperação |
| :--- | :--- | :---: |
| **Provedor externo indisponível / timeout / HTTP 429 / 5xx** | Pipeline Polly (`AttemptTimeout` 6–20s, `TotalTimeout` 15–60s, `MaxRetryAttempts=2` com backoff exponencial + jitter + `ShouldRetryAfterHeader=true`, `CircuitBreaker` 60%/8 req/20s, `ConcurrencyLimiter=8`); fallback autorizado sem dados fictícios | Automática (`20 s` half-open) |
| **Redis temporariamente indisponível (`docker pause`)** | `/api/v1/currencies` mantém `HTTP 200` via PostgreSQL + fallback automático para rate limiter local; `aurora.fallback.used` registrado | `0,33 s` após `unpause` |
| **PostgreSQL temporariamente indisponível (`docker pause`)** | Falha controlada sem corrupção de dados; após restauração, todas as contagens permanecem íntegras | `0,31 s` após `unpause` |
| **Interrupção de réplica (`docker stop api-2`)** | `api-1` continua atendendo `5/5` HTTP `200` sem erro | Imediata (`0 s` na réplica ativa) |
| **Reinicialização da API (`docker restart api-1`)** | Reconexão automática a PostgreSQL e Redis; `/health/ready` retorna `HTTP 200` | `3,84 s` |
| **Concorrência & Cancelamento (`RefCountedGate`)** | Testes de estresse com 48 workers concorrentes, cancelamento em espera/produtor e exceções: `0` deadlocks, `0` `ObjectDisposedException`, `ActiveSingleFlightKeyCount == 0` | Imediata |

---

## 6. Observabilidade (Fase 4.8)

A API consolida OpenTelemetry nativo em `Program.cs` e `AuroraMetrics.cs` (`MeterName = "Aurora.FinancialPlatform"`, versão `3.0.0-beta.2`), sem duplicação de telemetria e com cardinalidade estritamente controlada (somente literais fixos em tags):

- **Métricas customizadas:** `aurora.cache.hits`, `aurora.cache.misses`, `aurora.cache.errors`, `aurora.provider.calls`, `aurora.provider.duration`, `aurora.ingestion.runs`, `aurora.ingestion.duration`, `aurora.ratelimit.rejected` (`scope=distributed|local_fallback`), `aurora.fallback.used` (`domain`, `reason`).
- **Métricas e traces de runtime/infra:** `AspNetCore`, `HttpClient` (com filtro de URLs sensíveis EIA/BEA), `System.Runtime` (GC, ThreadPool, CPU, working set) e `Npgsql` (pool de conexões e tempo de consulta PostgreSQL), correlacionados com logs JSON estruturados (`IncludeScopes=true`, `CorrelationId` / `TraceId`).
- **Coleta local reproduzível (sem stack paga/permanente):**
  ```powershell
  dotnet-counters monitor --process-id <PID> --counters Aurora.FinancialPlatform,System.Runtime,Npgsql,Microsoft.AspNetCore.Hosting
  ```

---

## 7. Limitações Conhecidas

- **Hardware único compartilhado:** os testes de `1` vs. `2` instâncias compartilham os mesmos 12 vCPUs do WSL 2 com k6, PostgreSQL e Redis; o ganho demonstrado localmente é de redução de `-41%` a `-47%` no pico de CPU por réplica e alta disponibilidade de réplica, não de `2x` throughput linear (que exige nós computacionais independentes e carga open-loop).
- **Proxy reverso em produção:** o rate limiter utiliza `Connection.RemoteIpAddress` diretamente por segurança contra spoofing de `X-Forwarded-For`; em produção atrás de reverse proxy/CDN confiável, deve-se configurar `ForwardedHeadersMiddleware` restrito aos IPs conhecidos do proxy/ingress.
- **Widgets TradingView:** os iframes oficiais de exibição (`/markets/*`) são carregados sob demanda (`IntersectionObserver` + `requestIdleCallback`), permanecendo fora do controle do bundle Aurora FX.


## 8. Observatório — laboratório de 2026-12-05

O baseline anterior continua histórico. A nova carga tem respostas geográficas/financeiras e mix diferentes; não se afirma melhoria percentual ou equivalência com os 1.292 req/s do cenário `full` anterior. O observatório usa os mesmos mecanismos de cache, isolamento de HTTP, leases e rate limiting. A stack normal não teve limites relaxados; a capacidade foi medida em PostgreSQL/Redis descartáveis, com credenciais de teste, ingestão desligada, transporte externo bloqueado e somente dados financeiros públicos. Nenhuma chave definitiva foi lida.

O script k6 existente passou a oferecer `SCENARIO=observatory_cold` (16 iterações, uma VU) e `SCENARIO=observatory` (50s, rampa 1/10/25/50/75/1 VUs). Cada iteração solicita um dos oito snapshots e uma aba real de BRA/USA. Os checks exigem valores decimais string, referência, sincronização, série e identidade da resposta. As duas réplicas compartilham PostgreSQL, Redis e orçamento por IP; elas competem no mesmo host, portanto não demonstram escalabilidade linear de máquinas independentes.

Resultados finais com código final, 1.507 observações econômicas públicas e **1.102 registros ECB** no banco descartável:

| Cenário | Requisições válidas | req/s | p50 | p95 | p99 | máximo | erros inesperados |
|---|---:|---:|---:|---:|---:|---:|---:|
| Frio/aquecimento, 1 VU, 16 iterações | 32 | 5,45 | 17,29ms | 192,88ms | 2,29s | 3,21s | 0 |
| Uma réplica, rampa de 50s | 20.244 | 404,42 | 6,96ms | 44,60ms | 72,74ms | 119,30ms | 0 |
| Duas réplicas, mesma rampa | 21.026 | 420,17 | 5,59ms | 32,70ms | 63,03ms | 2,86s | 0 |

A rampa tem alvo de 75 VUs; o contador amostrado atingiu **74 VUs**. Houve 100% de checks semânticos nos três cenários. O máximo de 2,86s na execução com duas réplicas permanece registrado; a inicialização da segunda réplica não foi isolada do ensaio. A pequena diferença de throughput não comprova ganho linear. As medições iniciais sem histórico FX completo não substituem estes resultados finais.

Ensaios operacionais: em duas réplicas limitadas a 60/60s, 80 requisições produziram **60 HTTP 200 e 20 HTTP 429 esperados**, sem 5xx. Redis pausado manteve snapshot HTTP 200 via PostgreSQL; PostgreSQL pausado manteve snapshot previamente cacheado HTTP 200; parada da segunda réplica manteve a primeira HTTP 200. As 1.507 observações do banco descartável permaneceram presentes após as falhas. Isso não comprova leitura fria durante indisponibilidade de PostgreSQL: sem dado cacheado a falha deve permanecer explícita, não inventar valores.

Antes das falhas, Redis registrou 44.790 hits e 143 misses (99,68% sobre esses contadores agregados), zero evictions; PostgreSQL tinha 89 seq scans e 8 index scans acumulados desde sua criação, incluindo migrations e preparação, sem alegação de delta zero. Uma amostra durante carga mostrou API 112,51% CPU / 103,1 MiB, Redis 9,04% / 10,05 MiB e PostgreSQL 0% / 43,05 MiB. São amostras pontuais, não médias nem picos. A memória da API após os ensaios chegou a 189,8 MiB; não é memória gráfica do browser.

### Renderização e limites observados

Globe.GL e Three.js são carregados em chunk exclusivo da Visão Geral: aproximadamente **2.058 kB / 582 kB gzip**, contra entrada geral de **75,58 kB / 23,65 kB gzip**. Há aviso de chunk grande, registrado sem elevar limites ou escondê-lo; o motor não entra nas demais rotas. Geometria Natural Earth local evita dependência de CDN no hover. O perfil mede `renderer.info.render.frame`, frame time do agendador, qualidade e recursos; não usa uma segunda renderização própria.

DPR e curvatura descem em duas janelas de 2s abaixo de 45 FPS; no menor nível, três janelas consecutivas abaixo de 30 FPS acionam o mapa geográfico real. Subida de qualidade exige quatro janelas estáveis >55 FPS. A renderização pausa com documento oculto ou globo fora da tela. Perda de contexto mantém seleção por SVG e lista; retry recria uma única cena. Redução de movimento desliga rotação automática e transições. Não se promete 60 FPS em hardware que não foi medido.

Perfil completo inicial: Chrome 158, Edge 158, Firefox 153 e WebKit 26.5 em Windows headless; viewport 1440×1000 e Chrome 390×844. Chrome observou 29,5–47,3 FPS, mobile 30,2–48,4, Edge 24,8–41,3 e Firefox 21,3–27 antes de adaptação; WebKit 5,3–14,3 ativou corretamente o mapa. Após o refinamento adaptativo, Chrome em economia observou 26,3–38,7 FPS (frame p95 33,4–50,2ms), Firefox 25,8–35,7 (p95 33,3–53ms); WebKit novamente passou pelos três níveis e pelo fallback. A meta de 60 FPS não foi comprovada neste laboratório; a alternativa geográfica permanece necessária no WebKit testado. Essas medições não equivalem a Safari/iOS físico ou dispositivo Android real.

LCP observado: Chrome 532ms, mobile 500ms, Edge 524ms, Firefox 865ms, WebKit 1514ms. **LCP não mede a pintura do conteúdo do canvas**. CLS: 0,0068 / 0,0203 / 0,0067 / 0 / 0 respectivamente. Máximo Event Timing de interações de laboratório: 112 / 80 / 80 / 56 / 176ms, **proxy de INP, não INP de campo**. Long tasks Chrome: dez, máximo 223ms; mobile oito, máximo 197ms; Edge dez, máximo 245ms. A ausência da API nos outros engines não significa zero long tasks. Heap observado no perfil completo: Chrome 124,85MB, mobile 82,90MB, Edge 94,07MB; não foi medida VRAM. O renderizador reportou 578 geometrias e zero texturas neste material sem textura.

Seis montagens por navegação SPA, com GC de laboratório e widgets externos bloqueados apenas para isolar o motor: heap 60,91→65,57MB (64,35→65,57MB após aquecimento), um canvas em cada montagem, 447 nós após aquecimento e zero erros. Isso não prova ausência de crescimento em sessões longas. O teste unitário verifica descarte de renderer/contexto e observadores; o E2E verifica remoção da cena e seleção após perda de contexto.

Evidências JSON e PNG ficam fora do Git, no diretório de visualizações autorizado da sessão. Os testes de interação e falha passaram nos quatro engines; a compatibilidade funcional não implica igual desempenho de WebGL. Capturas desktop, painel, mercados, mobile e tema claro/inglês acompanham a homologação local.


O ticker mantém o embed original após a correção de seu carregamento tardio; scripts que já começaram a baixar concluem em wrapper destacado e são descartados em load/error. Não há iframe extra, proxy ou tratamento de cotações. A verificação de desempenho acima mede o mesmo motor geográfico e layout; não atribui ao Aurora controle sobre latência e renderização do serviço externo.

---

## 9. Engenharia de Desempenho v3.2.0 — Cache L1/L2, Índice Composto e Benchmarks k6

> **Escopo:** todas as medições abaixo foram executadas **exclusivamente em ambiente local** (Docker Desktop, host único), com `AURORA_EXTERNAL_PROVIDERS_DISABLED=true` e `AURORA_INGESTION_ENABLED=false` (zero chamadas a provedores externos). Os resultados **não** representam capacidade comprovada do plano gratuito Azure App Service F1 em produção.

### 9.1 Otimizações Aplicadas

1. **Cache multinível L1/L2 (`RedisFinancialCache`):**
   - Adicionada camada L1 em memória (`IMemoryCache`, `SizeLimit = 512`, `Size = 1` por entrada, TTL limitado a `30 s`) à frente do cache distribuído L2 (Redis).
   - Hidratação automática da L1 em *hits* de L2; *single-flight* com *double-check* mantido para evitar *cache stampede*; `RemoveAsync` invalida simultaneamente L1 e L2.
2. **Índice composto PostgreSQL (`20261219160000_AddExchangeRateBaseLatestIndex`):**
   - Novo índice `ix_exchange_rates_base_ref_ingested_desc` sobre `exchange_rates (base_currency, reference_timestamp DESC, ingested_at_utc DESC)`.
   - Alinha exatamente o plano de execução à consulta de taxas mais recentes por moeda-base.

### 9.2 `EXPLAIN ANALYZE` — Antes vs. Depois (`aurora-fx-postgres-1`)

Consulta: `exchange_rates WHERE base_currency = 'USD' ORDER BY reference_timestamp DESC, ingested_at_utc DESC LIMIT 400`.

| Fase | Plano de Execução | Planning | Execution | Melhoria |
| :--- | :--- | ---: | ---: | ---: |
| **Antes (baseline v3.1.0)** | `Seq Scan` + `top-N heapsort` | `432,309 ms` | `1.088,811 ms` | — |
| **Depois (índice composto v3.2.0)** | `Index Scan using ix_exchange_rates_base_ref_ingested_desc` | `2,511 ms` | **`1,477 ms`** | **`737×`** |

### 9.3 Benchmarks Locais `k6` (`grafana/k6:0.54.0`, 1 instância)

Mix balanceado de 5 endpoints: `/api/v1/currencies`, `/api/v1/rates/latest?base=USD`, `/api/v1/economics/indicators`, `/api/v1/commodities` e `/api/v1/providers`.

**Série A — Rate limiting padrão elevado (`AURORA_RATE_LIMIT_PERMIT=100000/min`):** evidencia o comportamento real de throttling (`HTTP 429`) acima de 100k req/min, mantendo estabilidade de memória (sem vazamento no *soak* de 60s).

| Cenário | VUs / Duração | Requisições | RPS | `p50` | `p95` | `p99` | Memória API | Observação |
| :--- | :--- | ---: | ---: | ---: | ---: | ---: | ---: | :--- |
| `smoke` | 5 VUs / 15 s | `46.260` | `3.083,6` | `1,14 ms` | `2,12 ms` | `2,99 ms` | `97 MiB` | `0%` erro |
| `load` | 50 VUs / 25 s | `332.847` | `13.312,6` | `3,05 ms` | `6,97 ms` | `14,42 ms` | — | `83,85%` `HTTP 429` esperado |
| `stress` | 100 VUs / 25 s | `337.434` | `13.494,1` | `5,80 ms` | `17,09 ms` | `25,97 ms` | — | `70,37%` `HTTP 429` esperado |
| `spike` | 10→250→10 VUs | `472.889` | `18.914,6` | `9,11 ms` | `22,43 ms` | `38,46 ms` | — | `HTTP 429` sob rajada |
| `capacity` | 50→500 VUs | `629.263` | `20.971,0` | `10,72 ms` | `25,70 ms` | `42,37 ms` | — | `84,11%` `HTTP 429` esperado |
| `soak` | 50 VUs / 60 s | `1.075.227` | `17.920,1` | `2,45 ms` | `4,62 ms` | `7,46 ms` | `199,7 MiB` | Estável, sem vazamento |

Redis durante a série: `5.793.770` comandos totais, `65` hits / `14` misses no L2 (confirmando absorção massiva das leituras repetidas pela camada L1); PostgreSQL com `1` conexão ativa / `4` ociosas.

**Série B — Capacidade interna isolada (`AURORA_RATE_LIMIT_PERMIT=5000000/min`, contadores separados `200`/`429`/`5xx`):**

| Cenário | VUs / Duração | Reqs | RPS | `HTTP 200` | `HTTP 429` | `HTTP 5xx` | Timeout/Outro | `p50` | `p95` | `p99` | `max` |
| :--- | :--- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| `load` (a frio, sem *warmup*) | 50 VUs / 15 s | `100` | `5,81` | `50` | `0` | `0` | `50` (timeout 10s) | `8.605,59 ms` | `9.997,97 ms` | `9.998,50 ms` | `9.998,54 ms` |
| **`stress` (aquecido)** | **100 VUs / 15 s** | **`137.564`** | **`9.165,87`** | **`137.564`** | **`0`** | **`0`** | **`0`** | **`8,21 ms`** | **`25,46 ms`** | **`44,43 ms`** | **`128,76 ms`** |

> **Achado operacional:** o cenário `load` disparado imediatamente após a recriação do container (JIT .NET a frio + pool Npgsql vazio + disputa de CPU com compilação paralela no host) gerou 50 timeouts de 10 s antes do aquecimento, sem nenhum `HTTP 5xx`. Uma vez aquecido, o cenário `stress` de 100 VUs sustentou **`9.165,87 req/s`** com **`0` `HTTP 429`**, **`0` `HTTP 5xx`**, **`p95 = 25,46 ms`** e **`p99 = 44,43 ms`** (largamente abaixo das metas de `p95 < 500 ms` e `p99 < 1.000 ms`).

### 9.4 Comparação com Produção (Azure F1 Free)

Os números acima medem exclusivamente o ambiente local (12 vCPUs compartilhados em WSL 2, PostgreSQL e Redis em localhost). Em produção (Azure App Service Linux Free F1, `brazilsouth`, 1 GB RAM compartilhada, sem *Always On*, 60 min CPU/dia), o sistema está sujeito a *cold starts* e suspensão por inatividade, devendo ser avaliado separadamente pelas métricas reais registradas em [cloud-production.md](./cloud-production.md) e [runbooks-and-dr.md](../operations/runbooks-and-dr.md).

---

## 10. Hardening Final v3.2.0 — `EXPLAIN (ANALYZE, BUFFERS)` Warm-Buffer, Mix k6 e Soak 15 min

### 10.1 Correção Metodológica `EXPLAIN (ANALYZE, BUFFERS)` (`2.477` linhas)

A comparação anterior (`1.088,811 ms → 1,477 ms`, `737×`) misturou cache frio de disco com o ganho do índice. Medindo na **mesma sessão** com buffers aquecidos (`shared hit` apenas):

| Consulta (`LIMIT 400`) | `Seq Scan` (índice desativado) | Com `ix_exchange_rates_base_ref_ingested_desc` | Ganho real *warm-buffer* |
| :--- | :--- | :--- | :--- |
| `base_currency = 'USD'` (`1.540` linhas) | Planning `0,329 ms` · Exec **`0,562 ms`** (`50` buffers) | Planning **`0,069 ms`** · Exec **`0,145 ms`** (`68` buffers, `Index Scan`) | **`3,88×` mais rápido** (`-74,2%` exec, `-79,0%` planning) |
| `base_currency = 'EUR'` (`145` linhas) | Planning `0,069 ms` · Exec **`0,221 ms`** (`47` buffers) | Planning `0,102 ms` · Exec **`0,206 ms`** (`25` buffers, `Bitmap Scan`) | **`-46,8%` páginas lidas** (`1,07×` em tabela pequena) |

### 10.2 Suíte `k6` Aprimorada (Sem Concorrência de Builds)

Mix: `50%` `cached` (`/currencies`, `/rates/latest?base=USD`, `/providers`), `30%` `db_uncached` (`/assets/search`, `/rates/history`, `/calendar/events`), `20%` `compute` (`POST /convert`, `POST /calculators/compound-interest`).

| Cenário | Reqs | RPS | `200` | `429` | `5xx` | Timeout | `p50` | `p95` | `p99` | `max` | Observação |
| :--- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | :--- |
| `cold` (10 VUs, 10 s, rotas corrigidas) | **`46.773`** | **`4.675,81`** | **`46.773` (100%)** | `0` | `0` | `0` | `1,48 ms` | **`4,65 ms`** | **`6,35 ms`** | `462,66 ms` | `cached p95=2,80`, `db p95=5,73`, `compute p95=3,16` |
| `recovery` (20→100→10 VUs, 55 s)* | `42.934` | `779,85` | `34.353` | `0` | `0` | `0` | `1,39 ms` | `6,01 ms` | `10,46 ms` | `70,08 ms` | `8.581` `400/404` de 2 rotas mal digitadas no script\* |
| `soak` (25 VUs, **`900 s` / 15 min**)* | **`217.908`** | `242,09` | `174.327` | **`0`** | **`0`** | **`0`** | `1,89 ms` | **`6,79 ms`** | **`10,45 ms`** | `37,24 ms` | `43.581` `400/404` de 2 rotas mal digitadas no script\* |

*\*Nos ensaios `recovery` e `soak`, os parâmetros `symbol=` (em vez de `quote=`) e `/calendar` (em vez de `/calendar/events`) produziram exatamente `20%` de respostas `400`/`404` (`http_other`). Todos os `80%` restantes (incluindo 100% de `cached`, `compute` e `/assets/search`) retornaram `HTTP 200`, com `0` `429`, `0` `5xx` e `0` timeouts. O script corrigido foi revalidado no cenário `cold` acima com `100,00%` `HTTP 200`.*

**Telemetria `soak` (15 amostras @ 60 s):**
- **Memória API:** `144,0 MiB` (inicial pós-GC) → estável entre **`114,6–127,9 MiB`** (`126,4 MiB` na amostra #15 — **zero vazamento**).
- **CPU API:** `30,58–55,99%` em carga (`4,07%` no final).
- **Redis:** `2,02M → 1,99M` de memória (`+406.640` comandos; `hits 105→348`, `misses 91→94`).
- **PostgreSQL:** `1` conexão ativa / `1–2` conexões ociosas constantes.
