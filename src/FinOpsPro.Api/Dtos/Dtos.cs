using System.ComponentModel.DataAnnotations;
using FinOpsPro.Data.Domain;

namespace FinOpsPro.Api.Dtos;

// ===================== Autenticação =====================

public sealed record LoginRequest(
    [Required, EmailAddress] string Email,
    [Required, MinLength(6)] string Senha);

public sealed record UsuarioDto(int Id, string Nome, string Email, string Departamento, IReadOnlyList<string> Perfis);

public sealed record LoginResponse(string Token, DateTime ExpiraEmUtc, UsuarioDto Usuario);

// ===================== Público / câmbio =====================

public sealed record MoedaDto(string Codigo, string Nome, string Simbolo);

public sealed record FeriadoDto(DateOnly Data, string Nome, string Abrangencia, string DiaSemana);

public sealed record PoliticaPublicaDto(string Categoria, decimal LimitePorItemBrl, decimal ComprovanteObrigatorioAcimaBrl, DateOnly VigenteDesde);

/// <summary>Resposta da consulta de câmbio: taxa, datas, origem e a regra aplicada.</summary>
public sealed record CotacaoDto(
    string Moeda,
    DateOnly DataSolicitada,
    DateOnly DataCotacao,
    decimal Taxa,
    decimal? CotacaoCompra,
    decimal? CotacaoVenda,
    string? TipoBoletim,
    string Regra,
    string DescricaoRegra,
    string Fonte,
    bool VeioDoCache,
    DateTime? ConsultadoEmUtc,
    decimal? ValorOriginal,
    decimal? ValorConvertidoBrl);

public sealed record CotacaoManualRequest(
    [Required, StringLength(3, MinimumLength = 3)] string Moeda,
    [Required] DateOnly Data,
    [Range(0.000001, 100000)] decimal CotacaoCompra,
    [Range(0.000001, 100000)] decimal CotacaoVenda,
    [Required, StringLength(200, MinimumLength = 5)] string Justificativa);

// ===================== Cadastros =====================

public sealed record ItemDto(int Id, string Nome);

public sealed record CentroCustoDto(int Id, string Codigo, string Nome);

public sealed record ViagemDto(int Id, string Titulo, string Destino, string Pais, DateOnly DataInicio, DateOnly DataFim, string? Finalidade);

public sealed record CadastrosDto(
    IReadOnlyList<ItemDto> Categorias,
    IReadOnlyList<CentroCustoDto> CentrosCusto,
    IReadOnlyList<MoedaDto> Moedas,
    IReadOnlyList<ItemDto> Tags,
    IReadOnlyList<ViagemDto> Viagens);

public sealed record NovaViagemRequest(
    [Required, StringLength(120, MinimumLength = 3)] string Titulo,
    [Required, StringLength(100)] string Destino,
    [Required, StringLength(2, MinimumLength = 2)] string Pais,
    [Required] DateOnly DataInicio,
    [Required] DateOnly DataFim,
    [StringLength(300)] string? Finalidade);

public sealed record CategoriaDto(int Id, string Nome, string? Descricao, bool Ativa,
    decimal? LimitePorItemBrl, decimal? ComprovanteObrigatorioAcimaBrl, DateOnly? PoliticaVigenteDesde, int QuantidadeDespesas);

public sealed record CategoriaRequest(
    [Required, StringLength(60, MinimumLength = 3)] string Nome,
    [StringLength(200)] string? Descricao,
    bool Ativa,
    [Range(0.01, 1_000_000)] decimal LimitePorItemBrl,
    [Range(0, 1_000_000)] decimal ComprovanteObrigatorioAcimaBrl);

// ===================== Adiantamentos =====================

public sealed record NovoAdiantamentoRequest(
    int? ViagemId,
    [Required, StringLength(3, MinimumLength = 3)] string Moeda,
    [Range(0.01, 10_000_000)] decimal Valor,
    [Required, StringLength(300, MinimumLength = 5)] string Justificativa);

public sealed record DecisaoRequest([StringLength(300)] string? Comentario);

public sealed record PagarAdiantamentoRequest(DateOnly? DataPagamento);

public sealed record AdiantamentoDto(
    int Id, string Codigo, string Solicitante, int SolicitanteId, string? Viagem, int? ViagemId,
    string Moeda, decimal ValorSolicitado, string Justificativa, string Status,
    decimal? TaxaAplicada, DateOnly? DataTaxa, string? RegraCambio, decimal? ValorBrl,
    DateOnly? DataPagamento, DateOnly? DataLimitePrestacao, bool Vencido, int? PrestacaoId, DateTime CriadoEm);

// ===================== Prestações / despesas =====================

public sealed record NovaPrestacaoRequest(
    [Required, StringLength(120, MinimumLength = 3)] string Titulo,
    int? AdiantamentoId,
    int? ViagemId);

public sealed record ComprovanteRequest(
    [Required, RegularExpression("^(Recibo|NotaFiscal)$")] string Tipo,
    [Required, StringLength(60)] string NumeroDocumento,
    [Required] DateOnly DataEmissao,
    [Range(0.01, 10_000_000)] decimal ValorDocumento,
    string? ChaveAcesso,
    string? CnpjEmitente,
    string? RazaoSocialEmitente,
    string? NomePrestador,
    string? DocumentoPrestador,
    string? PaisEmissao);

public sealed record NovaDespesaRequest(
    [Range(1, int.MaxValue)] int CategoriaId,
    [Range(1, int.MaxValue)] int CentroCustoId,
    [Required, StringLength(3, MinimumLength = 3)] string Moeda,
    [Required] DateOnly DataDespesa,
    [Range(0.01, 10_000_000)] decimal ValorOriginal,
    [Required, StringLength(150, MinimumLength = 3)] string Descricao,
    [StringLength(300)] string? Justificativa,
    int[]? TagIds,
    ComprovanteRequest? Comprovante);

public sealed record ComprovanteDto(string Tipo, string NumeroDocumento, DateOnly DataEmissao, decimal ValorDocumento, string Emitente);

public sealed record DespesaDto(
    int Id, string Descricao, string Categoria, string CentroCusto, DateOnly DataDespesa,
    string Moeda, decimal ValorOriginal, decimal TaxaAplicada, DateOnly DataTaxa, string RegraCambio,
    string? OrigemCotacao, decimal ValorBrl, bool ForaDaPolitica, bool ExigeComprovante, string? Justificativa,
    ComprovanteDto? Comprovante, IReadOnlyList<string> Tags);

public sealed record AprovacaoDto(string Aprovador, string Decisao, string? Comentario, DateTime DecididoEm);

public sealed record HistoricoDto(string? De, string Para, string Usuario, string? Observacao, DateTime Em);

public sealed record PrestacaoResumoDto(
    int Id, string Codigo, string Titulo, string Solicitante, string Status,
    string? Adiantamento, decimal TotalDespesasBrl, decimal ValorAdiantadoBrl, decimal SaldoBrl,
    int QuantidadeDespesas, DateTime CriadoEm, DateTime? EnviadaEm);

public sealed record PrestacaoDetalheDto(
    int Id, string Codigo, string Titulo, int SolicitanteId, string Solicitante, string Status, bool PodeEditar,
    AdiantamentoDto? Adiantamento, ViagemDto? Viagem,
    decimal TotalDespesasBrl, decimal ValorAdiantadoBrl, decimal SaldoBrl,
    IReadOnlyList<DespesaDto> Despesas, IReadOnlyList<AprovacaoDto> Aprovacoes, IReadOnlyList<HistoricoDto> Historico,
    IReadOnlyList<PagamentoDto> Pagamentos, DateTime CriadoEm, DateTime? EnviadaEm, DateTime? DecididaEm, DateTime? FinalizadaEm);

// ===================== Pagamentos =====================

public sealed record PagamentoDto(
    int Id, string Tipo, string Status, string Colaborador, decimal ValorBrl, DateOnly DataVencimento,
    DateOnly? DataLiquidacao, bool Vencido, string Descricao, string? Origem);

public sealed record LiquidarRequest(DateOnly? DataLiquidacao);

// ===================== Relatório de reconciliação =====================

public sealed record LinhaReconciliacaoDto(
    DateOnly Data, string Descricao, string Categoria, string Moeda, decimal ValorOriginal,
    decimal Taxa, DateOnly DataTaxa, string RegraCambio, decimal ValorBrl, decimal? VariacaoCambialBrl);

public sealed record ReconciliacaoDto(
    string Prestacao, string Titulo, string Solicitante, string Status, DateTime GeradoEmUtc,
    // Adiantamento
    string? Adiantamento, string? MoedaAdiantamento, decimal ValorAdiantadoMoeda, decimal? TaxaAdiantamento,
    DateOnly? DataTaxaAdiantamento, string? RegraCambioAdiantamento, decimal ValorAdiantadoBrl,
    // Despesas
    IReadOnlyList<LinhaReconciliacaoDto> Despesas, decimal TotalDespesasBrl,
    decimal TotalDespesasNaMoedaDoAdiantamento, decimal SaldoNaMoedaDoAdiantamento, decimal VariacaoCambialBrl,
    // Resultado
    decimal SaldoBrl, string Resultado, string Explicacao, PagamentoDto? PagamentoAcerto, bool Conferido);

// ===================== Painel =====================

public sealed record PainelDto(
    int AdiantamentosAbertos, int AdiantamentosVencidos, int PrestacoesRascunho,
    int AprovacoesPendentes, int PrestacoesParaFinalizar, int AdiantamentosParaPagar,
    int PagamentosPendentes, int PagamentosVencidos, IReadOnlyList<PagamentoDto> ProximosVencimentos);

internal static class Mapeamentos
{
    public static ViagemDto ToDto(this Viagem v) => new(v.Id, v.Titulo, v.Destino, v.Pais, v.DataInicio, v.DataFim, v.Finalidade);

    public static MoedaDto ToDto(this Moeda m) => new(m.Codigo, m.Nome, m.Simbolo);

    public static AdiantamentoDto ToDto(this Adiantamento a, DateOnly hoje) => new(
        a.Id, a.Codigo, a.Solicitante?.Nome ?? "", a.SolicitanteId, a.Viagem?.Titulo, a.ViagemId,
        a.Moeda?.Codigo ?? "", a.ValorSolicitado, a.Justificativa, a.Status.ToString(),
        a.TaxaAplicada, a.DataTaxa, a.RegraCambio, a.ValorBrl, a.DataPagamento, a.DataLimitePrestacao,
        a.EstaVencido(hoje), a.PrestacaoContas?.Id, a.CriadoEm);

    public static PagamentoDto ToDto(this Pagamento p, DateOnly hoje) => new(
        p.Id, p.Tipo.ToString(), p.Status.ToString(), p.Colaborador?.Nome ?? "", p.ValorBrl, p.DataVencimento,
        p.DataLiquidacao, p.EstaVencido(hoje), p.Descricao,
        p.PrestacaoContas?.Codigo ?? p.Adiantamento?.Codigo);

    public static ComprovanteDto? ToDto(this Comprovante? c) => c switch
    {
        NotaFiscal nf => new ComprovanteDto(nf.TipoComprovante, nf.NumeroDocumento, nf.DataEmissao, nf.ValorDocumento,
            $"{nf.RazaoSocialEmitente} (CNPJ {nf.CnpjEmitente})"),
        Recibo r => new ComprovanteDto(r.TipoComprovante, r.NumeroDocumento, r.DataEmissao, r.ValorDocumento,
            $"{r.NomePrestador} ({r.PaisEmissao})"),
        _ => null
    };

    public static DespesaDto ToDto(this Despesa d) => new(
        d.Id, d.Descricao, d.Categoria?.Nome ?? "", d.CentroCusto?.Codigo ?? "", d.DataDespesa,
        d.Moeda?.Codigo ?? "", d.ValorOriginal, d.TaxaAplicada, d.DataTaxa, d.RegraCambio,
        d.CotacaoCambio?.Origem.ToString(), d.ValorBrl, d.ForaDaPolitica, d.ExigeComprovante, d.Justificativa,
        d.Comprovante.ToDto(), d.Tags.Select(t => t.Nome).OrderBy(n => n).ToList());

    public static CotacaoDto ToDto(this Servicos.ResultadoCotacao r, decimal? valor = null) => new(
        r.Moeda.Codigo, r.DataSolicitada, r.DataTaxa, r.Taxa, r.Cotacao?.CotacaoCompra, r.Cotacao?.CotacaoVenda,
        r.Cotacao?.TipoBoletim, r.Regra.ToString(), r.DescricaoRegra, r.Fonte, r.VeioDoCache, r.ConsultadoEmUtc,
        valor, valor is null ? null : decimal.Round(valor.Value * r.Taxa, 2, MidpointRounding.AwayFromZero));
}
