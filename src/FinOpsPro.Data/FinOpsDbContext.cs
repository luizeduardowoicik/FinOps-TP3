using FinOpsPro.Data.Domain;
using Microsoft.EntityFrameworkCore;

namespace FinOpsPro.Data;

public class FinOpsDbContext(DbContextOptions<FinOpsDbContext> options) : DbContext(options)
{
    // Organização e acesso
    public DbSet<Usuario> Usuarios => Set<Usuario>();
    public DbSet<Perfil> Perfis => Set<Perfil>();
    public DbSet<UsuarioPerfil> UsuarioPerfis => Set<UsuarioPerfil>();
    public DbSet<Departamento> Departamentos => Set<Departamento>();
    public DbSet<CentroCusto> CentrosCusto => Set<CentroCusto>();
    public DbSet<ContaBancaria> ContasBancarias => Set<ContaBancaria>();

    // Câmbio e calendário
    public DbSet<Moeda> Moedas => Set<Moeda>();
    public DbSet<CotacaoCambio> Cotacoes => Set<CotacaoCambio>();
    public DbSet<Feriado> Feriados => Set<Feriado>();

    // Políticas
    public DbSet<CategoriaDespesa> Categorias => Set<CategoriaDespesa>();
    public DbSet<PoliticaDespesa> Politicas => Set<PoliticaDespesa>();
    public DbSet<Tag> Tags => Set<Tag>();

    // Operação
    public DbSet<Viagem> Viagens => Set<Viagem>();
    public DbSet<Adiantamento> Adiantamentos => Set<Adiantamento>();
    public DbSet<PrestacaoContas> Prestacoes => Set<PrestacaoContas>();
    public DbSet<Despesa> Despesas => Set<Despesa>();
    public DbSet<Comprovante> Comprovantes => Set<Comprovante>();
    public DbSet<NotaFiscal> NotasFiscais => Set<NotaFiscal>();
    public DbSet<Recibo> Recibos => Set<Recibo>();
    public DbSet<Aprovacao> Aprovacoes => Set<Aprovacao>();
    public DbSet<Pagamento> Pagamentos => Set<Pagamento>();
    public DbSet<HistoricoStatus> Historicos => Set<HistoricoStatus>();

    protected override void ConfigureConventions(ModelConfigurationBuilder b)
    {
        b.Properties<decimal>().HavePrecision(18, 2);
        b.Properties<StatusAdiantamento>().HaveConversion<string>().HaveMaxLength(20);
        b.Properties<StatusPrestacao>().HaveConversion<string>().HaveMaxLength(20);
        b.Properties<DecisaoAprovacao>().HaveConversion<string>().HaveMaxLength(20);
        b.Properties<TipoDocumentoAprovacao>().HaveConversion<string>().HaveMaxLength(20);
        b.Properties<TipoPagamento>().HaveConversion<string>().HaveMaxLength(20);
        b.Properties<StatusPagamento>().HaveConversion<string>().HaveMaxLength(20);
        b.Properties<OrigemCotacao>().HaveConversion<string>().HaveMaxLength(20);
        b.Properties<RegraCotacao>().HaveConversion<string>().HaveMaxLength(20);
    }

    protected override void OnModelCreating(ModelBuilder mb)
    {
        // ---------- Organização ----------
        mb.Entity<Usuario>(e =>
        {
            e.ToTable("Usuarios");
            e.HasIndex(x => x.Email).IsUnique();
            e.HasOne(x => x.Departamento).WithMany(d => d.Usuarios).HasForeignKey(x => x.DepartamentoId);
            // 1:1 Usuario ↔ ContaBancaria
            e.HasOne(x => x.ContaBancaria).WithOne(c => c.Usuario)
                .HasForeignKey<ContaBancaria>(c => c.UsuarioId).OnDelete(DeleteBehavior.Cascade);
        });

        mb.Entity<Perfil>(e =>
        {
            e.ToTable("Perfis");
            e.HasIndex(x => x.Nome).IsUnique();
        });

        // N:N explícito Usuario ↔ Perfil
        mb.Entity<UsuarioPerfil>(e =>
        {
            e.ToTable("UsuarioPerfis");
            e.HasKey(x => new { x.UsuarioId, x.PerfilId });
            e.HasOne(x => x.Usuario).WithMany(u => u.Perfis).HasForeignKey(x => x.UsuarioId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Perfil).WithMany(p => p.Usuarios).HasForeignKey(x => x.PerfilId).OnDelete(DeleteBehavior.Cascade);
        });

        mb.Entity<Departamento>(e =>
        {
            e.ToTable("Departamentos");
            e.HasIndex(x => x.Sigla).IsUnique();
        });

        mb.Entity<CentroCusto>(e =>
        {
            e.ToTable("CentrosCusto");
            e.HasIndex(x => x.Codigo).IsUnique();
            e.HasOne(x => x.Departamento).WithMany(d => d.CentrosCusto).HasForeignKey(x => x.DepartamentoId);
        });

        mb.Entity<ContaBancaria>(e => e.ToTable("ContasBancarias"));

        // ---------- Câmbio ----------
        mb.Entity<Moeda>(e =>
        {
            e.ToTable("Moedas");
            e.HasIndex(x => x.Codigo).IsUnique();
            e.Property(x => x.Codigo).IsFixedLength();
        });

        mb.Entity<CotacaoCambio>(e =>
        {
            e.ToTable("CotacoesCambio");
            e.HasIndex(x => new { x.MoedaId, x.DataSolicitada }).IsUnique();
            e.HasOne(x => x.Moeda).WithMany(m => m.Cotacoes).HasForeignKey(x => x.MoedaId);
        });

        mb.Entity<Feriado>(e =>
        {
            e.ToTable("Feriados");
            e.HasIndex(x => x.Data).IsUnique();
        });

        // ---------- Políticas ----------
        mb.Entity<CategoriaDespesa>(e =>
        {
            e.ToTable("CategoriasDespesa");
            e.HasIndex(x => x.Nome).IsUnique();
        });

        mb.Entity<PoliticaDespesa>(e =>
        {
            e.ToTable("PoliticasDespesa");
            e.HasIndex(x => new { x.CategoriaDespesaId, x.VigenteDesde }).IsUnique();
            e.HasOne(x => x.Categoria).WithMany(c => c.Politicas).HasForeignKey(x => x.CategoriaDespesaId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // N:N implícito Despesa ↔ Tag (tabela DespesaTag)
        mb.Entity<Tag>(e =>
        {
            e.ToTable("Tags");
            e.HasIndex(x => x.Nome).IsUnique();
            e.HasMany(x => x.Despesas).WithMany(d => d.Tags).UsingEntity("DespesaTag");
        });

        // ---------- Operação ----------
        mb.Entity<Viagem>(e =>
        {
            e.ToTable("Viagens");
            e.HasOne(x => x.Solicitante).WithMany(u => u.Viagens).HasForeignKey(x => x.SolicitanteId);
        });

        mb.Entity<Adiantamento>(e =>
        {
            e.ToTable("Adiantamentos");
            e.HasIndex(x => x.Codigo).IsUnique();
            e.HasIndex(x => new { x.SolicitanteId, x.Status });
            e.HasOne(x => x.Solicitante).WithMany().HasForeignKey(x => x.SolicitanteId);
            e.HasOne(x => x.Viagem).WithMany(v => v.Adiantamentos).HasForeignKey(x => x.ViagemId);
            e.HasOne(x => x.Moeda).WithMany().HasForeignKey(x => x.MoedaId);
            e.HasOne(x => x.CotacaoCambio).WithMany().HasForeignKey(x => x.CotacaoCambioId);
        });

        mb.Entity<PrestacaoContas>(e =>
        {
            e.ToTable("PrestacoesContas");
            e.HasIndex(x => x.Codigo).IsUnique();
            e.HasOne(x => x.Solicitante).WithMany().HasForeignKey(x => x.SolicitanteId);
            // 1:1 opcional Adiantamento ↔ PrestacaoContas (índice único filtrado gerado pelo EF)
            e.HasOne(x => x.Adiantamento).WithOne(a => a.PrestacaoContas)
                .HasForeignKey<PrestacaoContas>(x => x.AdiantamentoId);
            e.HasOne(x => x.Viagem).WithMany(v => v.Prestacoes).HasForeignKey(x => x.ViagemId);
        });

        mb.Entity<Despesa>(e =>
        {
            e.ToTable("Despesas");
            e.HasOne(x => x.PrestacaoContas).WithMany(p => p.Despesas).HasForeignKey(x => x.PrestacaoContasId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Categoria).WithMany(c => c.Despesas).HasForeignKey(x => x.CategoriaDespesaId);
            e.HasOne(x => x.CentroCusto).WithMany(c => c.Despesas).HasForeignKey(x => x.CentroCustoId);
            e.HasOne(x => x.Moeda).WithMany().HasForeignKey(x => x.MoedaId);
            e.HasOne(x => x.CotacaoCambio).WithMany().HasForeignKey(x => x.CotacaoCambioId);
            // 1:1 Despesa ↔ Comprovante
            e.HasOne(x => x.Comprovante).WithOne(c => c.Despesa)
                .HasForeignKey<Comprovante>(c => c.DespesaId).OnDelete(DeleteBehavior.Cascade);
        });

        // Herança TPH: Comprovante → NotaFiscal | Recibo
        mb.Entity<Comprovante>(e =>
        {
            e.ToTable("Comprovantes");
            e.HasDiscriminator<string>("Tipo")
                .HasValue<NotaFiscal>("NotaFiscal")
                .HasValue<Recibo>("Recibo");
            e.Property("Tipo").HasMaxLength(20);
        });

        mb.Entity<Aprovacao>(e =>
        {
            e.ToTable("Aprovacoes", t => t.HasCheckConstraint("CK_Aprovacoes_Documento",
                "([AdiantamentoId] IS NOT NULL AND [PrestacaoContasId] IS NULL) OR ([AdiantamentoId] IS NULL AND [PrestacaoContasId] IS NOT NULL)"));
            e.HasOne(x => x.Adiantamento).WithMany(a => a.Aprovacoes).HasForeignKey(x => x.AdiantamentoId);
            e.HasOne(x => x.PrestacaoContas).WithMany(p => p.Aprovacoes).HasForeignKey(x => x.PrestacaoContasId);
            e.HasOne(x => x.Aprovador).WithMany().HasForeignKey(x => x.AprovadorId);
        });

        mb.Entity<Pagamento>(e =>
        {
            e.ToTable("Pagamentos", t => t.HasCheckConstraint("CK_Pagamentos_Origem",
                "([AdiantamentoId] IS NOT NULL AND [PrestacaoContasId] IS NULL) OR ([AdiantamentoId] IS NULL AND [PrestacaoContasId] IS NOT NULL)"));
            e.HasIndex(x => new { x.Status, x.DataVencimento });
            e.HasOne(x => x.Adiantamento).WithMany(a => a.Pagamentos).HasForeignKey(x => x.AdiantamentoId);
            e.HasOne(x => x.PrestacaoContas).WithMany(p => p.Pagamentos).HasForeignKey(x => x.PrestacaoContasId);
            e.HasOne(x => x.Colaborador).WithMany().HasForeignKey(x => x.ColaboradorId);
        });

        mb.Entity<HistoricoStatus>(e =>
        {
            e.ToTable("HistoricoStatus");
            e.HasIndex(x => new { x.Entidade, x.EntidadeId });
            e.HasOne(x => x.Usuario).WithMany().HasForeignKey(x => x.UsuarioId);
        });

        RestringirExclusoesEmCascata(mb);
    }

    /// <summary>
    /// SQL Server não aceita múltiplos caminhos de cascata. Tudo vira Restrict,
    /// exceto as composições reais (parte não existe sem o todo).
    /// </summary>
    private static void RestringirExclusoesEmCascata(ModelBuilder mb)
    {
        var permitidas = new HashSet<(string Dependente, string Principal)>
        {
            (typeof(UsuarioPerfil).FullName!, typeof(Usuario).FullName!),
            (typeof(UsuarioPerfil).FullName!, typeof(Perfil).FullName!),
            (typeof(ContaBancaria).FullName!, typeof(Usuario).FullName!),
            (typeof(PoliticaDespesa).FullName!, typeof(CategoriaDespesa).FullName!),
            (typeof(Despesa).FullName!, typeof(PrestacaoContas).FullName!),
            (typeof(Comprovante).FullName!, typeof(Despesa).FullName!),
            ("DespesaTag", typeof(Despesa).FullName!),
            ("DespesaTag", typeof(Tag).FullName!),
        };

        foreach (var fk in mb.Model.GetEntityTypes().SelectMany(t => t.GetForeignKeys()))
        {
            if (fk.DeleteBehavior != DeleteBehavior.Cascade) continue;
            var par = (fk.DeclaringEntityType.Name, fk.PrincipalEntityType.Name);
            if (!permitidas.Contains(par))
                fk.DeleteBehavior = DeleteBehavior.Restrict;
        }
    }
}
