using FinOpsPro.Api.Dtos;
using FinOpsPro.Api.Integracoes.Ptax;
using FinOpsPro.Api.Servicos;
using FinOpsPro.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FinOpsPro.Api.Controllers;

/// <summary>Operações públicas (sem login).</summary>
[ApiController]
[Route("api/publico")]
[AllowAnonymous]
[Produces("application/json")]
public class PublicoController(FinOpsDbContext db, CambioService cambio, CalendarioService calendario, PtaxClient ptax) : ControllerBase
{
    /// <summary>[Público] Moedas aceitas pelo FinOps Pro.</summary>
    [HttpGet("moedas")]
    public async Task<ActionResult<IReadOnlyList<MoedaDto>>> Moedas(CancellationToken ct) =>
        Ok(await db.Moedas.AsNoTracking().Where(m => m.Ativa).OrderBy(m => m.Codigo)
            .Select(m => new MoedaDto(m.Codigo, m.Nome, m.Simbolo)).ToListAsync(ct));

    /// <summary>[Público] Cotação PTAX (BCB) da moeda na data, com a regra aplicada. Opcionalmente converte um valor.</summary>
    /// <param name="moeda">Código ISO 4217, ex.: USD.</param>
    /// <param name="data">Data desejada (yyyy-MM-dd). Padrão: hoje. Fim de semana/feriado → dia útil anterior.</param>
    /// <param name="valor">Valor na moeda estrangeira para converter em BRL (opcional).</param>
    /// <param name="ct"></param>
    [HttpGet("cotacoes/{moeda}")]
    [ProducesResponseType<CotacaoDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<CotacaoDto>> Cotacao(string moeda, [FromQuery] DateOnly? data, [FromQuery] decimal? valor, CancellationToken ct)
    {
        if (valor is <= 0) return Problem(statusCode: 400, title: "Entrada inválida", detail: "O valor para conversão deve ser positivo.");
        var resultado = await cambio.ObterAsync(moeda, data ?? calendario.Hoje(), ct);
        return Ok(resultado.ToDto(valor));
    }

    /// <summary>[Público] Feriados cadastrados (afetam a PTAX e os vencimentos em dias úteis).</summary>
    [HttpGet("feriados")]
    public async Task<ActionResult<IReadOnlyList<FeriadoDto>>> Feriados([FromQuery] int? ano, CancellationToken ct)
    {
        var a = ano ?? calendario.Hoje().Year;
        var lista = await db.Feriados.AsNoTracking()
            .Where(f => f.Data >= new DateOnly(a, 1, 1) && f.Data <= new DateOnly(a, 12, 31))
            .OrderBy(f => f.Data).ToListAsync(ct);
        var culture = new System.Globalization.CultureInfo("pt-BR");
        return Ok(lista.Select(f => new FeriadoDto(f.Data, f.Nome, f.Abrangencia, culture.DateTimeFormat.GetDayName(f.Data.DayOfWeek))).ToList());
    }

    /// <summary>[Público] Política de despesas vigente por categoria (limites em BRL).</summary>
    [HttpGet("politicas")]
    public async Task<ActionResult<IReadOnlyList<PoliticaPublicaDto>>> Politicas(CancellationToken ct)
    {
        var hoje = calendario.Hoje();
        var categorias = await db.Categorias.AsNoTracking().Include(c => c.Politicas).Where(c => c.Ativa).OrderBy(c => c.Nome).ToListAsync(ct);
        return Ok(categorias
            .Select(c => (c.Nome, Politica: c.PoliticaVigenteEm(hoje)))
            .Where(x => x.Politica is not null)
            .Select(x => new PoliticaPublicaDto(x.Nome, x.Politica!.LimitePorItemBrl, x.Politica.ComprovanteObrigatorioAcimaBrl, x.Politica.VigenteDesde))
            .ToList());
    }

    /// <summary>[Público] Moedas disponíveis diretamente no Banco Central (consulta ao vivo).</summary>
    [HttpGet("moedas-bcb")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<IReadOnlyList<PtaxMoedaDto>>> MoedasBcb(CancellationToken ct) =>
        Ok(await ptax.ObterMoedasAsync(ct));
}
