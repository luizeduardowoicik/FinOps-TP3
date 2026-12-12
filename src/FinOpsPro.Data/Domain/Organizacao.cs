using System.ComponentModel.DataAnnotations;

namespace FinOpsPro.Data.Domain;

/// <summary>Pessoa que acessa o sistema. Pode ter um ou mais perfis (N:N via UsuarioPerfil).</summary>
public class Usuario : EntidadeBase
{
    [Required, StringLength(120, MinimumLength = 3)]
    public string Nome { get; private set; } = string.Empty;

    [Required, EmailAddress, StringLength(160)]
    public string Email { get; private set; } = string.Empty;

    [Required, StringLength(300)]
    public string SenhaHash { get; private set; } = string.Empty;

    public bool Ativo { get; private set; } = true;

    public int DepartamentoId { get; private set; }
    public Departamento? Departamento { get; private set; }

    /// <summary>1:1 — dados bancários para reembolso.</summary>
    public ContaBancaria? ContaBancaria { get; private set; }

    /// <summary>N:N com Perfil (tabela de junção explícita).</summary>
    public ICollection<UsuarioPerfil> Perfis { get; private set; } = new List<UsuarioPerfil>();

    public ICollection<Viagem> Viagens { get; private set; } = new List<Viagem>();

    private Usuario() { }

    public Usuario(string nome, string email, string senhaHash, int departamentoId)
    {
        if (string.IsNullOrWhiteSpace(nome)) throw new EntradaInvalidaException("Nome é obrigatório.");
        if (string.IsNullOrWhiteSpace(email) || !email.Contains('@')) throw new EntradaInvalidaException("E-mail inválido.");
        Nome = nome.Trim();
        Email = email.Trim().ToLowerInvariant();
        SenhaHash = senhaHash;
        DepartamentoId = departamentoId;
    }

    public void AtribuirPerfil(Perfil perfil)
    {
        if (Perfis.Any(p => p.PerfilId == perfil.Id && perfil.Id != 0)) return;
        Perfis.Add(new UsuarioPerfil(this, perfil));
    }

    public void DefinirContaBancaria(ContaBancaria conta) => ContaBancaria = conta;

    public void Desativar() => Ativo = false;
}

/// <summary>Perfil de acesso: Solicitante, Aprovador ou Financeiro.</summary>
public class Perfil : EntidadeBase
{
    [Required, StringLength(40)]
    public string Nome { get; private set; } = string.Empty;

    [StringLength(200)]
    public string? Descricao { get; private set; }

    public ICollection<UsuarioPerfil> Usuarios { get; private set; } = new List<UsuarioPerfil>();

    private Perfil() { }

    public Perfil(string nome, string? descricao)
    {
        Nome = nome;
        Descricao = descricao;
    }
}

/// <summary>Junção N:N Usuario × Perfil com dado próprio (data de atribuição).</summary>
public class UsuarioPerfil
{
    public int UsuarioId { get; private set; }
    public Usuario? Usuario { get; private set; }

    public int PerfilId { get; private set; }
    public Perfil? Perfil { get; private set; }

    public DateTime AtribuidoEm { get; private set; } = DateTime.UtcNow;

    private UsuarioPerfil() { }

    public UsuarioPerfil(Usuario usuario, Perfil perfil)
    {
        Usuario = usuario;
        Perfil = perfil;
        UsuarioId = usuario.Id;
        PerfilId = perfil.Id;
    }
}

public class Departamento : EntidadeBase
{
    [Required, StringLength(80)]
    public string Nome { get; private set; } = string.Empty;

    [Required, StringLength(10)]
    public string Sigla { get; private set; } = string.Empty;

    public ICollection<Usuario> Usuarios { get; private set; } = new List<Usuario>();
    public ICollection<CentroCusto> CentrosCusto { get; private set; } = new List<CentroCusto>();

    private Departamento() { }

    public Departamento(string nome, string sigla)
    {
        Nome = nome;
        Sigla = sigla.ToUpperInvariant();
    }
}

/// <summary>Centro de custo ao qual cada despesa é alocada.</summary>
public class CentroCusto : EntidadeBase
{
    [Required, StringLength(20)]
    public string Codigo { get; private set; } = string.Empty;

    [Required, StringLength(100)]
    public string Nome { get; private set; } = string.Empty;

    public bool Ativo { get; private set; } = true;

    public int DepartamentoId { get; private set; }
    public Departamento? Departamento { get; private set; }

    public ICollection<Despesa> Despesas { get; private set; } = new List<Despesa>();

    private CentroCusto() { }

    public CentroCusto(string codigo, string nome, Departamento departamento)
    {
        Codigo = codigo;
        Nome = nome;
        Departamento = departamento;
        DepartamentoId = departamento.Id;
    }
}

/// <summary>1:1 com Usuario: conta para crédito de reembolsos.</summary>
public class ContaBancaria : EntidadeBase
{
    public int UsuarioId { get; private set; }
    public Usuario? Usuario { get; private set; }

    [Required, StringLength(60)]
    public string Banco { get; private set; } = string.Empty;

    [Required, StringLength(10), RegularExpression(@"^\d{1,6}(-\w)?$", ErrorMessage = "Agência inválida.")]
    public string Agencia { get; private set; } = string.Empty;

    [Required, StringLength(20)]
    public string Conta { get; private set; } = string.Empty;

    [StringLength(120)]
    public string? ChavePix { get; private set; }

    private ContaBancaria() { }

    public ContaBancaria(string banco, string agencia, string conta, string? chavePix)
    {
        Banco = banco;
        Agencia = agencia;
        Conta = conta;
        ChavePix = chavePix;
    }
}
