using FinOpsPro.Api.Dtos;
using FinOpsPro.Api.Seguranca;
using FinOpsPro.Api.Servicos;
using FinOpsPro.Data.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FinOpsPro.Api.Controllers;

[ApiController]
[Route("api")]
[Authorize]
[Produces("application/json")]
public class CadastrosController(CadastroService cadastros, CambioService cambio) : ControllerBase
{
    /// <summary>[Autenticado] Listas para formulários: categorias, centros de custo, moedas, tags e minhas viagens.</summary>
    [HttpGet("cadastros")]
    public async Task<ActionResult<CadastrosDto>> Listas(CancellationToken ct) =>
        Ok(await cadastros.ListasAsync(User.UsuarioId(), ct));

    /// <summary>[Autenticado] Cadastra uma viagem do usuário logado.</summary>
    [HttpPost("viagens")]
    [Authorize(Roles = Perfis.Solicitante)]
    public async Task<ActionResult<ViagemDto>> CriarViagem(NovaViagemRequest req, CancellationToken ct) =>
        Ok(await cadastros.CriarViagemAsync(User.UsuarioId(), req, ct));

    /// <summary>[Autenticado] Painel com pendências e vencimentos do usuário.</summary>
    [HttpGet("painel")]
    public async Task<ActionResult<PainelDto>> Painel(CancellationToken ct) =>
        Ok(await cadastros.PainelAsync(User, ct));

    /// <summary>[Financeiro] Registra cotação manual (contingência quando o BCB está indisponível).</summary>
    [HttpPost("cotacoes/manual")]
    [Authorize(Roles = Perfis.Financeiro)]
    public async Task<ActionResult<CotacaoDto>> CotacaoManual(CotacaoManualRequest req, CancellationToken ct)
    {
        var r = await cambio.RegistrarManualAsync(req.Moeda, req.Data, req.CotacaoCompra, req.CotacaoVenda, req.Justificativa, ct);
        return Ok(r.ToDto());
    }

    /// <summary>[Financeiro] Pagamentos e vencimentos. status: todos | pendentes | vencidos | liquidados.</summary>
    [HttpGet("pagamentos")]
    [Authorize(Roles = Perfis.Financeiro)]
    public async Task<ActionResult<IReadOnlyList<PagamentoDto>>> Pagamentos([FromQuery] string? status, CancellationToken ct) =>
        Ok(await cadastros.ListarPagamentosAsync(status, ct));

    /// <summary>[Financeiro] Liquida (dá baixa) num reembolso ou devolução.</summary>
    [HttpPost("pagamentos/{id:int}/liquidar")]
    [Authorize(Roles = Perfis.Financeiro)]
    public async Task<ActionResult<PagamentoDto>> Liquidar(int id, LiquidarRequest req, CancellationToken ct) =>
        Ok(await cadastros.LiquidarAsync(id, User.UsuarioId(), req.DataLiquidacao, ct));
}

/// <summary>CRUD de categorias de despesa (com política de limites).</summary>
[ApiController]
[Route("api/categorias")]
[Authorize]
[Produces("application/json")]
public class CategoriasController(CadastroService cadastros) : ControllerBase
{
    /// <summary>[Autenticado] Lista categorias com a política vigente.</summary>
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<CategoriaDto>>> Listar(CancellationToken ct) =>
        Ok(await cadastros.ListarCategoriasAsync(ct));

    /// <summary>[Autenticado] Detalhe de uma categoria.</summary>
    [HttpGet("{id:int}")]
    public async Task<ActionResult<CategoriaDto>> Obter(int id, CancellationToken ct) =>
        Ok(await cadastros.ObterCategoriaAsync(id, ct));

    /// <summary>[Financeiro] Cria categoria e sua política inicial.</summary>
    [HttpPost]
    [Authorize(Roles = Perfis.Financeiro)]
    public async Task<ActionResult<CategoriaDto>> Criar(CategoriaRequest req, CancellationToken ct)
    {
        var criada = await cadastros.CriarCategoriaAsync(req, ct);
        return CreatedAtAction(nameof(Obter), new { id = criada.Id }, criada);
    }

    /// <summary>[Financeiro] Atualiza; limites alterados geram nova política vigente a partir de hoje.</summary>
    [HttpPut("{id:int}")]
    [Authorize(Roles = Perfis.Financeiro)]
    public async Task<ActionResult<CategoriaDto>> Atualizar(int id, CategoriaRequest req, CancellationToken ct) =>
        Ok(await cadastros.AtualizarCategoriaAsync(id, req, ct));

    /// <summary>[Financeiro] Exclui categoria sem despesas (regra CATEGORIA_EM_USO).</summary>
    [HttpDelete("{id:int}")]
    [Authorize(Roles = Perfis.Financeiro)]
    public async Task<IActionResult> Excluir(int id, CancellationToken ct)
    {
        await cadastros.ExcluirCategoriaAsync(id, ct);
        return NoContent();
    }
}
