

Trabalho final de **Tópicos em Programação III (2026.2)** — cenário **17 · FinOps Pro**.

Sistema para **solicitante, aprovador e financeiro** gerenciarem despesas em várias moedas, adiantamentos, prestações de contas, aprovações e vencimentos. O câmbio vem da **PTAX do Banco Central**, com uma regra registrada para fins de semana e feriados.

| Item | Valor |
|---|---|
| Integrante | Luiz Eduardo Woicik |
| Cenário | 17 — FinOps Pro (despesas multimoeda) |
| Interface | http://localhost:5080 |
| Swagger | http://localhost:5100/swagger |
| Serviço externo | PTAX/BCB — https://dadosabertos.bcb.gov.br/dataset/taxas-de-cambio-todos-os-boletins-diarios |

---

## 1. Arquitetura

Solução .NET com **3 projetos** que participam da execução (organização *Web + API + Data*):

```
FinOpsPro.slnx
├── src/FinOpsPro.Data   → domínio (22 entidades), DbContext, configurações EF, migrations, seed
├── src/FinOpsPro.Api    → controllers, serviços de regra, integração PTAX, JWT, Swagger
└── src/FinOpsPro.Web    → front-end (SPA em HTML/CSS/JS) que consome a API
```

- **ASP.NET Core 10**, **EF Core 10**, **SQL Server**.
- Regras de negócio **encapsuladas nas entidades** (setters privados, métodos como `Enviar`, `Aprovar` e `Finalizar`) e orquestradas por serviços (`PrestacaoService`, `AdiantamentoService`, `CambioService`...), registrados no `Program.cs`.
- Integração em classe própria: `PtaxClient` (HttpClient tipado por DI), com DTOs `PtaxCotacaoDto` e `PtaxRespostaDto<T>`.
- Erros padronizados em **ProblemDetails**. Uma regra de negócio violada devolve **422** com o campo `regra` (ex.: `SEGREGACAO_FUNCOES`).

### Entidades (22 tipos, 21 tabelas)

| # | Entidade | Papel |
|---|---|---|
| 1 | Usuario | pessoa que acessa o sistema |
| 2 | Perfil | Solicitante, Aprovador, Financeiro |
| 3 | UsuarioPerfil | **N:N explícito** Usuario × Perfil (com data de atribuição) |
| 4 | Departamento | agrupa usuários e centros de custo |
| 5 | CentroCusto | alocação de cada despesa |
| 6 | ContaBancaria | **1:1** com Usuario (conta para reembolso) |
| 7 | Moeda | ISO 4217 |
| 8 | CotacaoCambio | taxa usada: data pedida, data efetiva, origem e regra (também é o cache) |
| 9 | Feriado | calendário bancário |
| 10 | CategoriaDespesa | **recurso com CRUD completo** |
| 11 | PoliticaDespesa | limites por categoria, com vigência (1:N) |
| 12 | Tag | **N:N implícito** com Despesa (tabela `DespesaTag`) |
| 13 | Viagem | agrupa adiantamentos e prestações |
| 14 | Adiantamento | valor entregue antes da viagem |
| 15 | PrestacaoContas | **1:1 opcional** com Adiantamento |
| 16 | Despesa | valor original, taxa, data da taxa, regra e valor em BRL |
| 17 | Comprovante | **abstrata — herança TPH** · **1:1** com Despesa |
| 18 | NotaFiscal | herda de Comprovante (chave de 44 dígitos, CNPJ) |
| 19 | Recibo | herda de Comprovante (prestador, país; invoices do exterior) |
| 20 | Aprovacao | trilha de decisões |
| 21 | Pagamento | adiantamento, reembolso ou devolução, com **vencimento** |
| 22 | HistoricoStatus | auditoria de mudanças de status |

O diagrama está em [`docs/diagrama-er.md`](docs/diagrama-er.md), o escopo em [`docs/ESCOPO.md`](docs/ESCOPO.md) e os casos de uso em [`docs/casos-de-uso.md`](docs/casos-de-uso.md).

---

## 2. Pré-requisitos

- **.NET SDK 10.0.100** ou superior (`dotnet --version`)
- **SQL Server**: LocalDB (Windows), SQL Server Express/Developer, ou Docker
- Ferramenta do EF: `dotnet tool install --global dotnet-ef` (ou `dotnet tool update --global dotnet-ef`)
- Acesso à internet para a PTAX (`olinda.bcb.gov.br`)

## 3. Configuração local

### 3.1 SQL Server

**Opção A — LocalDB (Windows):** já é o padrão em `appsettings.json`. Não precisa fazer nada.

**Opção B — Docker:**

```bash
cp .env.example .env          # troque a senha dentro do .env
docker compose up -d
cd src/FinOpsPro.Api
dotnet user-secrets set "ConnectionStrings:FinOps" "Server=localhost,1433;Database=FinOpsPro;User Id=sa;Password=SUA_SENHA;TrustServerCertificate=True"
```

### 3.2 Chave do JWT (fora do Git)

```bash
cd src/FinOpsPro.Api
dotnet user-secrets set "Jwt:Chave" "uma-chave-longa-com-pelo-menos-32-caracteres!!"
```

> Sem a chave, em **Development** a API gera uma chave temporária e avisa no log; nesse caso os tokens deixam de valer quando a API reinicia. Nenhuma senha ou chave está versionada.

## 4. Restaurar, migrar e executar

Na raiz do repositório:

```bash
dotnet restore FinOpsPro.slnx
dotnet build FinOpsPro.slnx

# 1ª vez: gerar a migration inicial e VERSIONAR a pasta Migrations
dotnet ef migrations add InicialFinOps --project src/FinOpsPro.Data --startup-project src/FinOpsPro.Api

# aplicar no banco (a API também aplica sozinha ao iniciar)
dotnet ef database update --project src/FinOpsPro.Data --startup-project src/FinOpsPro.Api
```

Em dois terminais:

```bash
dotnet run --project src/FinOpsPro.Api    # http://localhost:5100/swagger
dotnet run --project src/FinOpsPro.Web    # http://localhost:5080
```

Ao iniciar, a API aplica as migrations pendentes e roda o **seed idempotente**: cada registro é procurado pela chave natural antes de ser criado, então reiniciar não duplica dados. Para **recomeçar a demonstração do zero**:

```bash
dotnet ef database drop -f --project src/FinOpsPro.Data --startup-project src/FinOpsPro.Api
dotnet run --project src/FinOpsPro.Api
```

## 5. Perfis de demonstração
**Foram criados botões para facilitar o acesso (que obviamente não deveriam existir em uma aplicação real) e agilizar testes e apresentação**

Senha de todos: **`Demo@2026`**

| Usuário | Perfis | Departamento |
|---|---|---|
| ana@finops.local | Solicitante | Comercial |
| bruno@finops.local | Aprovador | Comercial |
| carla@finops.local | Financeiro | Financeiro |
| diego@finops.local | Solicitante **e** Aprovador | Tecnologia |

### Dados de teste (seed)

- 3 perfis, 3 departamentos, centros de custo `CC-100`, `CC-200` e `CC-300`, 8 moedas e os feriados nacionais de 2026 e 2027.
- 5 categorias com política (ex.: Hospedagem com limite de R$ 6.000/item; Alimentação com limite de R$ 350 e comprovante acima de R$ 50).
- Viagem **"NRF Retail Week — Nova York"** (12 a 17/11/2026), com o sábado 14/11 e o **domingo-feriado 15/11**.
- **ADT-2026-0001**: Ana, US$ 1.000,00, status **Aprovado** (aguardando o financeiro pagar).
- **ADT-2026-0002**: Diego, € 800,00, status Solicitado (serve para demonstrar a segregação de funções).
- **PC-2026-0001**: prestação em BRL do Diego (rascunho, sem adiantamento → gera reembolso).

## 6. Roteiro do teste de aceite

> *Lançar uma despesa em moeda estrangeira, registrar a taxa e a data usadas, converter o valor e aprovar a prestação. O relatório deve reconciliar adiantamento e despesas.*

1. **Carla (Financeiro)** → *Adiantamentos* → aba *Pendentes* → **ADT-2026-0001** → data `06/11/2026` → **Pagar (PTAX)**.
   A API consulta a PTAX de 06/11/2026, grava a cotação e converte US$ 1.000 em BRL. O prazo para prestar contas fica em 10 dias úteis após o fim da viagem.
2. **Ana (Solicitante)** → *Adiantamentos* → **Prestar contas**. A prestação é criada e vinculada ao adiantamento (1:1).
3. Ana lança a despesa: Hospedagem · `CC-100` · **USD** · data **15/11/2026** · valor **780,00** · "Hotel — 3 diárias" · comprovante *Recibo* (nº `INV-5521`, prestador "Hilton Midtown", país `US`, valor 780,00).
   - A prévia já mostra a regra: **15/11/2026 é domingo e feriado nacional → usa a PTAX de fechamento de 13/11/2026**.
   - Ao salvar, a despesa guarda **taxa**, **data da taxa**, **regra** e **valor em BRL**.
4. (Opcional — regra) Lançar "Jantar com cliente", Alimentação, US$ 120 **sem justificativa** → **422 `DESPESA_ACIMA_LIMITE`**. Informar a justificativa e salvar.
5. Ana → **Enviar para aprovação**. Sem comprovante nas despesas que exigem → **422 `COMPROVANTE_OBRIGATORIO`**.
6. **Bruno (Aprovador)** → *Prestações* → *Pendentes* → **Aprovar**.
   (Regra: Diego aprovando a própria prestação ou adiantamento → **422 `SEGREGACAO_FUNCOES`**.)
7. **Carla (Financeiro)** → **Finalizar e gerar acerto**. O adiantamento passa a *Prestado*, e o sistema gera **Devolução** ou **Reembolso** com vencimento em 5 dias úteis (pulando fins de semana e feriados).
8. **Relatório de reconciliação**: mostra o adiantado em BRL − despesas em BRL = saldo, o saldo na moeda, a **variação cambial** (taxa da despesa × taxa do adiantamento) e a conferência ✅.
9. Confirmar no SQL Server:

```sql
SELECT Codigo, Status, ValorBrl, TaxaAplicada, DataTaxa FROM Adiantamentos;
SELECT Descricao, ValorOriginal, TaxaAplicada, DataTaxa, RegraCambio, ValorBrl FROM Despesas;
SELECT DataSolicitada, DataCotacao, CotacaoVenda, Origem, Regra, DescricaoRegra, ConsultadoEm FROM CotacoesCambio;
SELECT Codigo, Status, TotalDespesasBrl, ValorAdiantadoBrl, SaldoBrl FROM PrestacoesContas;
SELECT Tipo, Status, ValorBrl, DataVencimento FROM Pagamentos;
```

…e pela API: `GET /api/prestacoes/{id}/reconciliacao`.

### Falhas tratadas para mostrar

| Situação | Como provocar | Resposta |
|---|---|---|
| Entrada inválida | `GET /api/publico/cotacoes/US1` | 400 |
| Moeda inexistente | escolher "XYZ" na tela de cotação | 404 |
| Data futura | cotação ou despesa com data de amanhã | 422 `COTACAO_DATA_FUTURA` |
| Sem resultado | período sem boletim PTAX | 404 com o período consultado |
| BCB indisponível | desligar a rede, ou mudar `Ptax:BaseUrl` para um host inválido | 503, com mensagem amigável na tela |
| Sem token | `GET /api/adiantamentos` sem Authorization | 401 |
| Perfil errado | Ana chamando `POST /api/adiantamentos/1/pagar` | 403 |

**Contingência:** se o BCB estiver fora do ar na apresentação, o financeiro pode registrar uma taxa em `POST /api/cotacoes/manual` (origem `Manual`, com justificativa). Toda cotação usada fica gravada em `CotacoesCambio` com **origem**, **data pedida**, **data efetiva** e **ConsultadoEm**. É essa a evidência da consulta real, e também a identificação de origem e data quando o dado vem do cache.

## 7. API

### Operações públicas (sem token)

| Método | Rota | Descrição |
|---|---|---|
| POST | `/api/auth/login` | autentica e devolve o JWT |
| GET | `/api/publico/cotacoes/{moeda}?data=&valor=` | PTAX com a regra aplicada (integração) |
| GET | `/api/publico/moedas` | moedas aceitas |
| GET | `/api/publico/feriados?ano=` | feriados do calendário bancário |
| GET | `/api/publico/politicas` | limites vigentes |
| GET | `/api/publico/moedas-bcb` | moedas direto do BCB |

### Operações autenticadas (principais)

| Perfil | Método | Rota |
|---|---|---|
| Solicitante | POST | `/api/adiantamentos` |
| Aprovador | POST | `/api/adiantamentos/{id}/aprovar` · `/rejeitar` |
| Financeiro | POST | `/api/adiantamentos/{id}/pagar` |
| Solicitante | POST | `/api/prestacoes` · `/{id}/despesas` · `/{id}/enviar` |
| Solicitante | PUT/DELETE | `/api/prestacoes/{id}/despesas/{despesaId}[/comprovante]` |
| Aprovador | POST | `/api/prestacoes/{id}/aprovar` · `/rejeitar` |
| Financeiro | POST | `/api/prestacoes/{id}/finalizar` |
| Todos | GET | `/api/prestacoes/{id}/reconciliacao` |
| Financeiro | GET/POST/PUT/DELETE | `/api/categorias` (**CRUD**) |
| Financeiro | GET/POST | `/api/pagamentos` · `/api/pagamentos/{id}/liquidar` |
| Financeiro | POST | `/api/cotacoes/manual` |

### Exemplo — requisição pública

```bash
curl "http://localhost:5100/api/publico/cotacoes/USD?data=2026-11-15&valor=780"
```

Resposta (formato; os valores vêm do BCB):

```json
{
  "moeda": "USD",
  "dataSolicitada": "2026-11-15",
  "dataCotacao": "2026-11-13",
  "taxa": 0.0,
  "regra": "DiaUtilAnterior",
  "descricaoRegra": "15/11/2026 é domingo e feriado nacional (Proclamação da República); aplicada a PTAX de fechamento do dia útil anterior (13/11/2026), ...",
  "fonte": "Banco Central do Brasil — PTAX",
  "veioDoCache": false,
  "valorConvertidoBrl": 0.0
}
```

### Exemplo — requisição autenticada

```bash
TOKEN=$(curl -s -X POST http://localhost:5100/api/auth/login \
  -H "Content-Type: application/json" \
  -d '{"email":"ana@finops.local","senha":"Demo@2026"}' | jq -r .token)

curl -X POST http://localhost:5100/api/prestacoes/2/despesas \
  -H "Authorization: Bearer $TOKEN" -H "Content-Type: application/json" \
  -d '{"categoriaId":1,"centroCustoId":1,"moeda":"USD","dataDespesa":"2026-11-15","valorOriginal":780,
       "descricao":"Hotel — 3 diárias","tagIds":[],
       "comprovante":{"tipo":"Recibo","numeroDocumento":"INV-5521","dataEmissao":"2026-11-15","valorDocumento":780,
                      "nomePrestador":"Hilton Midtown","paisEmissao":"US"}}'
```

Mais exemplos em `src/FinOpsPro.Api/FinOpsPro.Api.http`.

## 8. Integração externa: PTAX (Banco Central)

- **Endpoint:** `https://olinda.bcb.gov.br/olinda/servico/PTAX/versao/v1/odata/CotacaoMoedaPeriodo(...)`. É gratuito e não pede chave.
- **Documentação:** https://dadosabertos.bcb.gov.br/dataset/taxas-de-cambio-todos-os-boletins-diarios
- **Uso do dado:** cálculo do valor em BRL de despesas e adiantamentos, decisão de política (limite em BRL) e relatório de reconciliação.

**Regra aplicada (registrada em cada conversão):**
1. A taxa usada é a **PTAX de venda do boletim de fechamento**.
2. Para **sábado, domingo, feriado** ou dia sem boletim publicado (inclusive "hoje" antes das ~13h), usa-se o **fechamento do dia útil imediatamente anterior**. A busca volta até 10 dias, o que cobre o Carnaval e feriados emendados.
3. A cotação fica gravada com a data pedida, a data efetiva, a origem, a regra e o momento da consulta. As consultas seguintes da mesma moeda e data reutilizam o registro, então todas as conversões daquele dia usam a mesma taxa.
4. BRL não consulta o BCB (taxa 1).

## 9. Autoria e histórico de commits

| Integrante | Funcionalidades | Commits / PRs |
|---|---|---|
| _Nome 1_ | _ex.: domínio, migrations, seed, regras de prestação_ | _links_ |
| _Nome 2_ | _ex.: integração PTAX, front-end, relatório_ | _links_ |

Em programação em par, registrem a coautoria no commit:

```
Co-authored-by: Nome 2 <email@exemplo.com>
```
