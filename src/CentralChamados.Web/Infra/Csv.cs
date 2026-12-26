using System.Text;

namespace CentralChamados.Web.Infra;

/// <summary>Planilha CSV no formato que o Excel em português abre direto: ponto e vírgula e acentos.</summary>
public static class Csv
{
    public static byte[] Gerar(IEnumerable<string?[]> linhas)
    {
        var texto = new StringBuilder();
        foreach (var linha in linhas)
            texto.AppendJoin(';', linha.Select(Celula)).Append("\r\n");
        return [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(texto.ToString())];
    }

    private static string Celula(string? valor)
    {
        valor ??= "";
        // Um título como "=1+1" seria executado como fórmula. O apóstrofo faz a planilha tratar como texto.
        if (valor.Length > 0 && "=+-@\t\r".Contains(valor[0]))
            valor = "'" + valor;
        return $"\"{valor.Replace("\"", "\"\"")}\"";
    }
}
