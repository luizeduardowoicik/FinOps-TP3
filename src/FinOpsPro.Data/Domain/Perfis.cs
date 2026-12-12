namespace FinOpsPro.Data.Domain;

/// <summary>Nomes dos perfis (usados como roles no JWT).</summary>
public static class Perfis
{
    public const string Solicitante = "Solicitante";
    public const string Aprovador = "Aprovador";
    public const string Financeiro = "Financeiro";

    public static readonly string[] Todos = [Solicitante, Aprovador, Financeiro];
}
