namespace FinOpsPro.Data.Domain;

/// <summary>
/// Violação de uma regra de negócio. O <see cref="Codigo"/> identifica a regra
/// (ex.: SEGREGACAO_FUNCOES) e é devolvido pela API para a interface exibir.
/// </summary>
public class RegraNegocioException(string codigo, string mensagem) : Exception(mensagem)
{
    public string Codigo { get; } = codigo;
}

/// <summary>Recurso inexistente (404).</summary>
public class NaoEncontradoException(string mensagem) : Exception(mensagem);

/// <summary>Entrada inválida enviada pelo cliente (400).</summary>
public class EntradaInvalidaException(string mensagem) : Exception(mensagem);

/// <summary>Usuário autenticado sem permissão sobre o recurso (403).</summary>
public class AcessoNegadoException(string mensagem) : Exception(mensagem);

/// <summary>Serviço externo (ex.: PTAX/BCB) fora do ar ou respondendo errado (503).</summary>
public class ServicoExternoIndisponivelException(string servico, string mensagem, Exception? inner = null)
    : Exception(mensagem, inner)
{
    public string Servico { get; } = servico;
}
