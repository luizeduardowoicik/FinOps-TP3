# Documento de escopo — FinOps Pro (cenário 17)

## Problema
Empresas com colaboradores viajando ao exterior precisam controlar adiantamentos e despesas em moeda estrangeira, converter tudo para reais com uma taxa oficial e rastreável, aprovar com segregação de funções e acertar a diferença (reembolso ou devolução) dentro do prazo.

## Perfis

| Perfil | Responsabilidades |
|---|---|
| **Solicitante** | cadastra viagens, pede adiantamentos, abre prestações, lança despesas e comprovantes, envia para aprovação |
| **Aprovador** | aprova ou rejeita adiantamentos e prestações de outros colaboradores |
| **Financeiro** | paga adiantamentos (com PTAX), finaliza prestações, liquida acertos, mantém categorias e políticas, registra cotação manual em contingência |

Um usuário pode ter mais de um perfil (N:N), como o Diego, que é Solicitante e Aprovador.

## Regras de negócio

| Código | Regra |
|---|---|
| `COTACAO_OBRIGATORIA` | despesa ou adiantamento em moeda estrangeira só existe com cotação registrada (taxa + data) |
| `DiaUtilAnterior` (regra de câmbio) | data sem PTAX (fim de semana, feriado, boletim não publicado) usa o fechamento do dia útil anterior; a regra fica gravada |
| `COTACAO_DATA_FUTURA` / `DESPESA_DATA_FUTURA` | não há PTAX nem despesa em data futura |
| `DESPESA_ACIMA_LIMITE` | valor em BRL acima do limite da categoria exige justificativa |
| `COMPROVANTE_OBRIGATORIO` | acima do valor definido pela política, só é possível enviar com comprovante |
| `COMPROVANTE_DIVERGENTE` | o valor do comprovante deve bater com o da despesa |
| `DESPESA_FORA_DA_VIAGEM` | a data da despesa deve estar no período da viagem (±1 dia) |
| `SEGREGACAO_FUNCOES` | ninguém aprova, paga, finaliza ou liquida algo próprio |
| `STATUS_INVALIDO` / `PRESTACAO_BLOQUEADA` | máquina de estados: só se edita em Rascunho/Rejeitada |
| `ADIANTAMENTO_NAO_PAGO` | só se presta contas de adiantamento pago |
| `ADIANTAMENTO_JA_PRESTADO` | um adiantamento ↔ uma prestação (1:1) |
| `ADIANTAMENTO_VENCIDO_PENDENTE` | quem tem prestação vencida não pode pedir novo adiantamento |
| `ADIANTAMENTO_DUPLICADO` | só um adiantamento em aberto por viagem |
| `CATEGORIA_EM_USO` | categoria com despesas não pode ser excluída (deve ser desativada) |
| Vencimentos | prestação: 10 dias úteis após o fim da viagem; acerto: 5 dias úteis após a finalização (pula fins de semana e feriados) |

## Fluxos
- **Adiantamento:** Solicitado → Aprovado/Rejeitado → Pago (PTAX da data do pagamento) → Prestado
- **Prestação:** Rascunho → Enviada → Aprovada/Rejeitada (rejeitada volta a ser editável) → Finalizada
- **Pagamento:** Pendente → Liquidado

## Teste de aceite
Lançar uma despesa em moeda estrangeira, registrar a taxa e a data usadas, converter o valor e aprovar a prestação. O relatório deve reconciliar adiantamento e despesas. O roteiro passo a passo está no README, seção 6.

**Critérios de aceite**
1. A despesa grava `ValorOriginal`, `TaxaAplicada`, `DataTaxa`, `RegraCambio` e `ValorBrl`, e existe a linha correspondente em `CotacoesCambio` com origem e data da consulta.
2. Uma despesa num domingo/feriado usa a taxa do dia útil anterior, e a regra fica visível na tela e no banco.
3. A prestação passa por Enviada → Aprovada (por outro usuário) → Finalizada.
4. O relatório mostra adiantado BRL − despesas BRL = saldo, junto com o saldo na moeda e a variação cambial, e indica "conferido".
5. A finalização gera um Pagamento (reembolso ou devolução) com vencimento em dias úteis.

## API gratuita escolhida
**PTAX — Banco Central do Brasil (Olinda/OData)**, sem chave.
- `CotacaoMoedaPeriodo(moeda, dataInicial, dataFinalCotacao)` → `cotacaoCompra`, `cotacaoVenda`, `dataHoraCotacao`, `tipoBoletim`
- `Moedas` → lista de moedas

**Uso do retorno:** cálculo (conversão para BRL), decisão (limite da política em BRL), cadastro (registro da cotação) e relatório (reconciliação e variação cambial).

**Tratamentos:** entrada inválida (400), ausência de resultado (404), indisponibilidade/timeout/JSON inválido (503), cache com origem e data, cotação manual de contingência.
