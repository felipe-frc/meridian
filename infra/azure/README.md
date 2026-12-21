# Infraestrutura Azure como Código (Bicep) — Meridian

Os templates neste diretório codificam os recursos gratuitos do Resource Group `meridian-rg` em `brazilsouth`:

- `meridian-plan` — App Service Plan Linux Free **F1** (`reserved: true`).
- `meridian-gfi-api` — Web App `.NET 10` (`httpsOnly: true`, `minTlsVersion: 1.2`, `ftpsState: Disabled`, `http20Enabled: true`).
- `meridian-github-oidc` — User-Assigned Managed Identity com credencial federada `github-main` para deploy OIDC sem segredos fixos.
- Role assignment `Website Contributor` com escopo mínimo restrito ao recurso `meridian-gfi-api`.

> **Segurança e estado:** App Settings sensíveis (Neon, Upstash, EIA, BLS, BEA) são intencionalmente **excluídos** do Bicep para impedir exposição no Git ou sobrescrita acidental durante `what-if`/deployments.

## Validação e detecção de drift

```powershell
# Compilar e validar sintaxe sem acessar o Azure (sem custo)
az bicep build --file infra/azure/main.bicep --stdout | Out-Null

# Detectar drift contra meridian-rg sem modificar recursos
az deployment group what-if `
  --resource-group meridian-rg `
  --template-file infra/azure/main.bicep `
  --parameters infra/azure/parameters/production.bicepparam `
  --no-pretty-print
```

## Política de custos (R$ 0,00)

- Não alterar `sku.name` / `sku.tier` para planos pagos (`B1`, `S1`, etc.) sem autorização expressa.
- Alerta gratuito recomendado no portal Azure: criar orçamento mensal em *Cost Management + Billing → Budgets* com alerta de \$0,01 / \$1,00 (sem custo adicional).
- Recursos de outros projetos (`burger-house-rg`, `biblioteca-central-rg`) jamais devem ser referenciados aqui.
