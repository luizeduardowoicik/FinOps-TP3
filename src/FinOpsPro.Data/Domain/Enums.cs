namespace FinOpsPro.Data.Domain;

public enum StatusAdiantamento
{
    Solicitado,
    Aprovado,
    Rejeitado,
    Pago,
    Prestado
}

public enum StatusPrestacao
{
    Rascunho,
    Enviada,
    Aprovada,
    Rejeitada,
    Finalizada
}

public enum DecisaoAprovacao
{
    Aprovado,
    Rejeitado
}

public enum TipoDocumentoAprovacao
{
    Adiantamento,
    PrestacaoContas
}

public enum TipoPagamento
{
    /// <summary>Empresa entrega o adiantamento ao colaborador.</summary>
    Adiantamento,
    /// <summary>Empresa paga ao colaborador a diferença (despesas &gt; adiantamento).</summary>
    Reembolso,
    /// <summary>Colaborador devolve à empresa a sobra (adiantamento &gt; despesas).</summary>
    Devolucao
}

public enum StatusPagamento
{
    Pendente,
    Liquidado
}

public enum OrigemCotacao
{
    /// <summary>Consultada na API PTAX do Banco Central.</summary>
    BcbPtax,
    /// <summary>Informada manualmente pelo financeiro (ex.: BCB indisponível).</summary>
    Manual
}

public enum RegraCotacao
{
    /// <summary>Existe PTAX de fechamento na própria data.</summary>
    MesmaData,
    /// <summary>Data sem PTAX (fim de semana, feriado ou não publicada): usa o dia útil anterior.</summary>
    DiaUtilAnterior,
    /// <summary>Taxa informada manualmente pelo financeiro.</summary>
    Manual,
    /// <summary>Moeda nacional (BRL): taxa 1, sem consulta.</summary>
    MoedaNacional
}
