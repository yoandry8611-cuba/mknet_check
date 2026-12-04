using System.Globalization;
using System.Text;
using MKnETchecK.Core.Models;

namespace MKnETchecK.Data;

public static class CsvExporter
{
    private static string Q(string? s) => "\"" + (s ?? "").Replace("\"", "\"\"") + "\"";

    public static void ExportEvents(DataStore store, CheckerConfig cfg, string path)
    {
        var sb = new StringBuilder();
        sb.AppendLine("chequeador,destino,fecha_hora_local,estado,respuesta_ms,error");
        foreach (var e in store.GetEvents(cfg.Id, int.MaxValue).OrderBy(e => e.TimeUtc))
            sb.AppendLine(string.Join(',', Q(cfg.Name), Q(cfg.DisplayTarget), Q(e.TimeUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)),
                Q(StateName(e.State)), e.ResponseMs?.ToString("F2", CultureInfo.InvariantCulture) ?? "", Q(e.Error)));
        File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
    }

    public static void ExportSamples(DataStore store, CheckerConfig cfg, string path)
    {
        var sb = new StringBuilder();
        sb.AppendLine("chequeador,minuto_local,correctas,fallidas,disponibilidad_pct,media_ms,min_ms,max_ms");
        foreach (var s in store.GetSamples(cfg.Id))
        {
            long tot = s.Ok + s.Fail;
            sb.AppendLine(string.Join(',', Q(cfg.Name), Q(s.MinuteUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)), s.Ok, s.Fail,
                tot == 0 ? "" : (100.0 * s.Ok / tot).ToString("F1", CultureInfo.InvariantCulture),
                s.Ok > 0 ? (s.SumMs / s.Ok).ToString("F2", CultureInfo.InvariantCulture) : "",
                s.MinMs?.ToString("F2", CultureInfo.InvariantCulture) ?? "", s.MaxMs?.ToString("F2", CultureInfo.InvariantCulture) ?? ""));
        }
        File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
    }

    public static string StateName(CheckerState s) => s switch
    { CheckerState.Active => "ACTIVO", CheckerState.Inactive => "INACTIVO", CheckerState.Paused => "PAUSADO", _ => "COMPROBANDO" };
}
