# Casos de uso — FinOps Pro

```mermaid
flowchart LR
    S([Solicitante])
    A([Aprovador])
    F([Financeiro])
    V([Visitante])
    BCB[[PTAX / Banco Central]]

    subgraph Sistema FinOps Pro
      UC0(Consultar cotação PTAX)
      UC1(Cadastrar viagem)
      UC2(Solicitar adiantamento)
      UC3(Abrir prestação de contas)
      UC4(Lançar despesa multimoeda)
      UC5(Anexar comprovante)
      UC6(Enviar prestação)
      UC7(Aprovar/rejeitar adiantamento)
      UC8(Aprovar/rejeitar prestação)
      UC9(Pagar adiantamento)
      UC10(Finalizar prestação e gerar acerto)
      UC11(Liquidar reembolso/devolução)
      UC12(Manter categorias e políticas - CRUD)
      UC13(Registrar cotação manual)
      UC14(Emitir relatório de reconciliação)
    end

    V --> UC0
    S --> UC1 & UC2 & UC3 & UC4 & UC5 & UC6 & UC14
    A --> UC7 & UC8 & UC14
    F --> UC9 & UC10 & UC11 & UC12 & UC13 & UC14
    UC4 -. converte com .-> BCB
    UC9 -. converte com .-> BCB
    UC0 -. consulta .-> BCB
```

| Caso | Ator | Regra principal |
|---|---|---|
| Lançar despesa multimoeda | Solicitante | PTAX da data; fim de semana ou feriado → dia útil anterior; limite da política |
| Enviar prestação | Solicitante | comprovantes obrigatórios e justificativas |
| Aprovar | Aprovador | segregação de funções |
| Pagar adiantamento | Financeiro | PTAX da data do pagamento; vencimento da prestação em dias úteis |
| Finalizar | Financeiro | reconciliação; gera reembolso ou devolução com vencimento |
