using FinOpsPro.Data.Domain;
using FinOpsPro.Data.Seguranca;
using Microsoft.EntityFrameworkCore;

namespace FinOpsPro.Data.Seed;

/// <summary>
/// Seed idempotente: cada item é procurado pela sua chave natural (e-mail, código,
/// data...) e só é criado se não existir. Pode rodar quantas vezes quiser.
/// </summary>
public static class DbSeeder
{
    public const string SenhaDemo = "Demo@2026";

    public static async Task SeedAsync(FinOpsDbContext db, CancellationToken ct = default)
    {
        var hoje = DateOnly.FromDateTime(DateTime.Today);

        // ---------- Perfis ----------
        await GarantirAsync(db.Perfis, p => p.Nome == Perfis.Solicitante, () => new Perfil(Perfis.Solicitante, "Lança despesas, pede adiantamentos e presta contas."), db, ct);
        await GarantirAsync(db.Perfis, p => p.Nome == Perfis.Aprovador, () => new Perfil(Perfis.Aprovador, "Aprova ou rejeita adiantamentos e prestações de contas."), db, ct);
        await GarantirAsync(db.Perfis, p => p.Nome == Perfis.Financeiro, () => new Perfil(Perfis.Financeiro, "Paga adiantamentos, finaliza prestações e liquida acertos."), db, ct);
        await db.SaveChangesAsync(ct);

        // ---------- Departamentos e centros de custo ----------
        var com = await GarantirAsync(db.Departamentos, d => d.Sigla == "COM", () => new Departamento("Comercial", "COM"), db, ct);
        var tec = await GarantirAsync(db.Departamentos, d => d.Sigla == "TEC", () => new Departamento("Tecnologia", "TEC"), db, ct);
        var fin = await GarantirAsync(db.Departamentos, d => d.Sigla == "FIN", () => new Departamento("Financeiro", "FIN"), db, ct);
        await db.SaveChangesAsync(ct);

        var ccVendas = await GarantirAsync(db.CentrosCusto, c => c.Codigo == "CC-100", () => new CentroCusto("CC-100", "Vendas Internacionais", com), db, ct);
        await GarantirAsync(db.CentrosCusto, c => c.Codigo == "CC-200", () => new CentroCusto("CC-200", "Projetos de TI", tec), db, ct);
        await GarantirAsync(db.CentrosCusto, c => c.Codigo == "CC-300", () => new CentroCusto("CC-300", "Controladoria", fin), db, ct);
        await db.SaveChangesAsync(ct);

        // ---------- Usuários (1:1 conta bancária, N:N perfis) ----------
        var perfis = await db.Perfis.ToDictionaryAsync(p => p.Nome, ct);
        var ana = await GarantirUsuarioAsync(db, "Ana Souza", "ana@finops.local", com, [perfis[Perfis.Solicitante]], ("Banco do Brasil", "1234-5", "56789-0", "ana@finops.local"), ct);
        var bruno = await GarantirUsuarioAsync(db, "Bruno Lima", "bruno@finops.local", com, [perfis[Perfis.Aprovador]], ("Itaú", "0450", "11223-4", null), ct);
        await GarantirUsuarioAsync(db, "Carla Mendes", "carla@finops.local", fin, [perfis[Perfis.Financeiro]], ("Caixa", "0001", "99887-6", null), ct);
        var diego = await GarantirUsuarioAsync(db, "Diego Ramos", "diego@finops.local", tec, [perfis[Perfis.Solicitante], perfis[Perfis.Aprovador]], ("Nubank", "0001", "445566-7", "diego@finops.local"), ct);
        await db.SaveChangesAsync(ct);

        // ---------- Moedas ----------
        var moedas = new (string Cod, string Nome, string Simb)[]
        {
            ("BRL", "Real brasileiro", "R$"), ("USD", "Dólar dos Estados Unidos", "US$"), ("EUR", "Euro", "€"),
            ("GBP", "Libra esterlina", "£"), ("JPY", "Iene japonês", "¥"), ("CHF", "Franco suíço", "CHF"),
            ("CAD", "Dólar canadense", "C$"), ("AUD", "Dólar australiano", "A$")
        };
        foreach (var m in moedas)
            await GarantirAsync(db.Moedas, x => x.Codigo == m.Cod, () => new Moeda(m.Cod, m.Nome, m.Simb), db, ct);
        await db.SaveChangesAsync(ct);

        // ---------- Feriados nacionais (sem expediente bancário → sem PTAX) ----------
        foreach (var (data, nome) in FeriadosNacionais())
            await GarantirAsync(db.Feriados, f => f.Data == data, () => new Feriado(data, nome), db, ct);
        await db.SaveChangesAsync(ct);

        // ---------- Categorias + políticas (1:N com vigência) ----------
        var vigencia = new DateOnly(2026, 1, 1);
        var categorias = new (string Nome, string Desc, decimal Limite, decimal Comprovante)[]
        {
            ("Hospedagem", "Diárias de hotel", 6000m, 0m),
            ("Alimentação", "Refeições durante a viagem", 350m, 50m),
            ("Transporte local", "Táxi, aplicativo, metrô, aluguel de carro", 400m, 50m),
            ("Passagem aérea", "Bilhetes e taxas de embarque", 9000m, 0m),
            ("Outros", "Despesas diversas autorizadas", 300m, 50m)
        };
        foreach (var c in categorias)
        {
            var cat = await db.Categorias.Include(x => x.Politicas).FirstOrDefaultAsync(x => x.Nome == c.Nome, ct);
            if (cat is null)
            {
                cat = new CategoriaDespesa(c.Nome, c.Desc);
                db.Categorias.Add(cat);
            }
            if (cat.Politicas.Count == 0) cat.DefinirPolitica(c.Limite, c.Comprovante, vigencia);
        }
        await db.SaveChangesAsync(ct);

        // ---------- Tags (N:N com despesas) ----------
        foreach (var t in new[] { "Cliente", "Evento", "Reembolsável pelo cliente" })
            await GarantirAsync(db.Tags, x => x.Nome == t, () => new Tag(t), db, ct);
        await db.SaveChangesAsync(ct);

        // ---------- Cenário de demonstração ----------
        var usd = await db.Moedas.SingleAsync(m => m.Codigo == "USD", ct);
        var eur = await db.Moedas.SingleAsync(m => m.Codigo == "EUR", ct);
        var brl = await db.Moedas.SingleAsync(m => m.Codigo == "BRL", ct);

        // Viagem a Nova York: inclui sábado 14/11, domingo-feriado 15/11 (Proclamação da República).
        var viagemNy = await db.Viagens.FirstOrDefaultAsync(v => v.SolicitanteId == ana.Id && v.Titulo == "NRF Retail Week — Nova York", ct);
        if (viagemNy is null)
        {
            viagemNy = new Viagem(ana, "NRF Retail Week — Nova York", "Nova York", "US",
                new DateOnly(2026, 11, 12), new DateOnly(2026, 11, 17), "Reuniões com clientes e visita à feira.");
            db.Viagens.Add(viagemNy);
            await db.SaveChangesAsync(ct);
        }

        // ADT-2026-0001: aprovado, aguardando o financeiro pagar (o pagamento consulta a PTAX real).
        if (!await db.Adiantamentos.AnyAsync(a => a.Codigo == "ADT-2026-0001", ct))
        {
            var adt = new Adiantamento("ADT-2026-0001", ana, usd, 1000m, "Hospedagem e alimentação na NRF em Nova York.", viagemNy);
            adt.Aprovar(bruno, "Aprovado conforme orçamento do evento.");
            db.Adiantamentos.Add(adt);
            await db.SaveChangesAsync(ct);
            db.Historicos.Add(new HistoricoStatus(nameof(Adiantamento), adt.Id, null, nameof(StatusAdiantamento.Solicitado), ana.Id, "Criado pelo seed"));
            db.Historicos.Add(new HistoricoStatus(nameof(Adiantamento), adt.Id, nameof(StatusAdiantamento.Solicitado), nameof(StatusAdiantamento.Aprovado), bruno.Id, "Aprovado pelo seed"));
            await db.SaveChangesAsync(ct);
        }

        // ADT-2026-0002: Diego (solicitante E aprovador) — demonstra a segregação de funções.
        var viagemLis = await db.Viagens.FirstOrDefaultAsync(v => v.SolicitanteId == diego.Id && v.Titulo == "Implantação — Lisboa", ct);
        if (viagemLis is null)
        {
            viagemLis = new Viagem(diego, "Implantação — Lisboa", "Lisboa", "PT",
                new DateOnly(2027, 1, 18), new DateOnly(2027, 1, 22), "Implantação do sistema no cliente europeu.");
            db.Viagens.Add(viagemLis);
            await db.SaveChangesAsync(ct);
        }
        if (!await db.Adiantamentos.AnyAsync(a => a.Codigo == "ADT-2026-0002", ct))
        {
            var adt2 = new Adiantamento("ADT-2026-0002", diego, eur, 800m, "Diárias da implantação em Lisboa.", viagemLis);
            db.Adiantamentos.Add(adt2);
            await db.SaveChangesAsync(ct);
            db.Historicos.Add(new HistoricoStatus(nameof(Adiantamento), adt2.Id, null, nameof(StatusAdiantamento.Solicitado), diego.Id, "Criado pelo seed"));
            await db.SaveChangesAsync(ct);
        }

        // PC-2026-0001: prestação em BRL sem adiantamento (gera reembolso) — rascunho do Diego.
        if (!await db.Prestacoes.AnyAsync(p => p.Codigo == "PC-2026-0001", ct))
        {
            var pc = new PrestacaoContas("PC-2026-0001", "Visita técnica — Campinas", diego, null, null);
            var transporte = await db.Categorias.Include(c => c.Politicas).SingleAsync(c => c.Nome == "Transporte local", ct);
            var ccTi = await db.CentrosCusto.SingleAsync(c => c.Codigo == "CC-200", ct);
            var dataUber = new DateOnly(2026, 11, 25);
            var despesa = new Despesa(transporte, ccTi, brl, dataUber, 86.50m, "Aplicativo — aeroporto VCP ao cliente",
                null, 1m, dataUber, "Moeda nacional (BRL): taxa 1, sem consulta à PTAX.",
                transporte.PoliticaVigenteEm(dataUber), null, hoje >= dataUber ? hoje : dataUber);
            despesa.RegistrarComprovante(new Recibo("UB-88231", dataUber, 86.50m, "Uber do Brasil Tecnologia", "17.895.646/0001-87", "BR"));
            pc.AdicionarDespesa(despesa);
            db.Prestacoes.Add(pc);
            await db.SaveChangesAsync(ct);
            db.Historicos.Add(new HistoricoStatus(nameof(PrestacaoContas), pc.Id, null, nameof(StatusPrestacao.Rascunho), diego.Id, "Criado pelo seed"));
            await db.SaveChangesAsync(ct);
        }

        _ = ccVendas; // usado no roteiro de aceite (CC-100)
    }

    private static async Task<T> GarantirAsync<T>(DbSet<T> set, System.Linq.Expressions.Expression<Func<T, bool>> filtro,
        Func<T> criar, FinOpsDbContext db, CancellationToken ct) where T : class
    {
        var existente = set.Local.AsQueryable().FirstOrDefault(filtro) ?? await set.FirstOrDefaultAsync(filtro, ct);
        if (existente is not null) return existente;
        var novo = criar();
        set.Add(novo);
        return novo;
    }

    private static async Task<Usuario> GarantirUsuarioAsync(FinOpsDbContext db, string nome, string email, Departamento dep,
        Perfil[] perfis, (string Banco, string Agencia, string Conta, string? Pix) conta, CancellationToken ct)
    {
        var usuario = await db.Usuarios.Include(u => u.Perfis).Include(u => u.ContaBancaria)
            .FirstOrDefaultAsync(u => u.Email == email, ct);
        if (usuario is null)
        {
            usuario = new Usuario(nome, email, SenhaHasher.Gerar(SenhaDemo), dep.Id);
            db.Usuarios.Add(usuario);
        }
        foreach (var p in perfis) usuario.AtribuirPerfil(p);
        if (usuario.ContaBancaria is null)
            usuario.DefinirContaBancaria(new ContaBancaria(conta.Banco, conta.Agencia, conta.Conta, conta.Pix));
        return usuario;
    }

    /// <summary>Feriados nacionais 2026–2027, incluindo Carnaval (sem expediente bancário).</summary>
    public static IEnumerable<(DateOnly Data, string Nome)> FeriadosNacionais() =>
    [
        (new DateOnly(2026, 1, 1), "Confraternização Universal"),
        (new DateOnly(2026, 2, 16), "Carnaval (segunda-feira)"),
        (new DateOnly(2026, 2, 17), "Carnaval (terça-feira)"),
        (new DateOnly(2026, 4, 3), "Sexta-feira Santa"),
        (new DateOnly(2026, 4, 21), "Tiradentes"),
        (new DateOnly(2026, 5, 1), "Dia do Trabalho"),
        (new DateOnly(2026, 6, 4), "Corpus Christi"),
        (new DateOnly(2026, 9, 7), "Independência do Brasil"),
        (new DateOnly(2026, 10, 12), "Nossa Senhora Aparecida"),
        (new DateOnly(2026, 11, 2), "Finados"),
        (new DateOnly(2026, 11, 15), "Proclamação da República"),
        (new DateOnly(2026, 11, 20), "Dia Nacional de Zumbi e da Consciência Negra"),
        (new DateOnly(2026, 12, 25), "Natal"),
        (new DateOnly(2027, 1, 1), "Confraternização Universal"),
        (new DateOnly(2027, 2, 8), "Carnaval (segunda-feira)"),
        (new DateOnly(2027, 2, 9), "Carnaval (terça-feira)"),
        (new DateOnly(2027, 3, 26), "Sexta-feira Santa"),
        (new DateOnly(2027, 4, 21), "Tiradentes"),
        (new DateOnly(2027, 5, 1), "Dia do Trabalho"),
        (new DateOnly(2027, 5, 27), "Corpus Christi"),
        (new DateOnly(2027, 9, 7), "Independência do Brasil"),
        (new DateOnly(2027, 10, 12), "Nossa Senhora Aparecida"),
        (new DateOnly(2027, 11, 2), "Finados"),
        (new DateOnly(2027, 11, 15), "Proclamação da República"),
        (new DateOnly(2027, 11, 20), "Dia Nacional de Zumbi e da Consciência Negra"),
        (new DateOnly(2027, 12, 25), "Natal"),
    ];
}
