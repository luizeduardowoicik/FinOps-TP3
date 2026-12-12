using FinOpsPro.Data;
using Microsoft.EntityFrameworkCore;

namespace FinOpsPro.Api.Servicos;

/// <summary>Calendário bancário: fins de semana + feriados cadastrados.</summary>
public class CalendarioService(FinOpsDbContext db, TimeProvider relogio)
{
    public DateOnly Hoje() => DateOnly.FromDateTime(relogio.GetLocalNow().DateTime);

    public DateTime AgoraUtc() => relogio.GetUtcNow().UtcDateTime;

    public async Task<Dictionary<DateOnly, string>> FeriadosEntreAsync(DateOnly inicio, DateOnly fim, CancellationToken ct) =>
        await db.Feriados.AsNoTracking()
            .Where(f => f.Data >= inicio && f.Data <= fim)
            .ToDictionaryAsync(f => f.Data, f => f.Nome, ct);

    public async Task<bool> EhDiaUtilAsync(DateOnly data, CancellationToken ct) =>
        await MotivoDiaNaoUtilAsync(data, ct) is null;

    /// <summary>Descrição do porquê a data não é dia útil (ou null se for).</summary>
    public async Task<string?> MotivoDiaNaoUtilAsync(DateOnly data, CancellationToken ct)
    {
        var fimDeSemana = data.DayOfWeek switch
        {
            DayOfWeek.Saturday => "sábado",
            DayOfWeek.Sunday => "domingo",
            _ => null
        };
        var feriado = await db.Feriados.AsNoTracking().Where(f => f.Data == data).Select(f => f.Nome).FirstOrDefaultAsync(ct);

        return (fimDeSemana, feriado) switch
        {
            (null, null) => null,
            (not null, null) => fimDeSemana,
            (null, not null) => $"feriado nacional ({feriado})",
            _ => $"{fimDeSemana} e feriado nacional ({feriado})"
        };
    }

    /// <summary>Soma N dias úteis (pula fins de semana e feriados). Usado nos vencimentos.</summary>
    public async Task<DateOnly> AdicionarDiasUteisAsync(DateOnly inicio, int dias, CancellationToken ct)
    {
        var feriados = await FeriadosEntreAsync(inicio, inicio.AddDays(dias * 3 + 15), ct);
        var data = inicio;
        var contados = 0;
        while (contados < dias)
        {
            data = data.AddDays(1);
            if (data.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) continue;
            if (feriados.ContainsKey(data)) continue;
            contados++;
        }
        return data;
    }
}
