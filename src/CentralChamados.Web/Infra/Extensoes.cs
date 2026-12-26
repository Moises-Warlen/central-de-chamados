using System.Security.Claims;
using CentralChamados.Web.Dominio;
using CentralChamados.Web.Servicos;

namespace CentralChamados.Web.Infra;

public static class Extensoes
{
    private static readonly TimeZoneInfo Brasilia = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");

    public static UsuarioAtual ParaUsuarioAtual(this ClaimsPrincipal principal) => new(
        principal.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? throw new InvalidOperationException("Usuário não autenticado."),
        principal.IsInRole(Perfis.Tecnico),
        int.TryParse(principal.FindFirstValue(FabricaDeClaims.ClienteId), out var clienteId) ? clienteId : null);

    /// <summary>Converte de UTC para o horário de Brasília na hora de mostrar.</summary>
    public static string NoHorarioLocal(this DateTime utc) =>
        TimeZoneInfo.ConvertTimeFromUtc(utc, Brasilia).ToString("dd/MM/yyyy HH:mm");

    public static DateTime InicioDoDiaEmUtc(this DateOnly dia) =>
        TimeZoneInfo.ConvertTimeToUtc(dia.ToDateTime(TimeOnly.MinValue), Brasilia);

    public static DateOnly DiaEmBrasilia(this DateTime utc) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(utc, Brasilia));

    public static DateOnly HojeEmBrasilia(this TimeProvider relogio) => relogio.GetUtcNow().UtcDateTime.DiaEmBrasilia();

    /// <summary>Exemplos: "há 5 min", "há 3 h" e "há 2 dias".</summary>
    public static string HaQuantoTempo(this DateTime utc, DateTime agora) => (agora - utc) switch
    {
        { TotalMinutes: < 1 } => "agora",
        { TotalMinutes: < 60 } t => $"há {(int)t.TotalMinutes} min",
        { TotalHours: < 24 } t => $"há {(int)t.TotalHours} h",
        { TotalDays: < 2 } => "há 1 dia",
        var t => $"há {(int)t.TotalDays} dias"
    };

    /// <summary>Exemplo: "Bruna Exemplo" vira "BE". Aparece no círculo ao lado do nome.</summary>
    public static string Iniciais(this string nome)
    {
        var partes = nome.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var letras = partes.Length > 1 ? $"{partes[0][0]}{partes[^1][0]}" : nome[..Math.Min(2, nome.Length)];
        return letras.ToUpperInvariant();
    }

    public static string EmTamanhoDeArquivo(this int bytes) =>
        bytes < 1024 * 1024 ? $"{Math.Max(1, bytes / 1024)} KB" : $"{bytes / 1024.0 / 1024.0:0.0} MB";

    public static async Task<byte[]> LerAsync(this IFormFile arquivo)
    {
        using var memoria = new MemoryStream();
        await arquivo.CopyToAsync(memoria);
        return memoria.ToArray();
    }

    /// <summary>Exemplo: 95 vira "1h35".</summary>
    public static string EmHoras(this int minutos) => $"{minutos / 60}h{minutos % 60:00}";
}
