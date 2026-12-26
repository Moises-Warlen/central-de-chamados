namespace CentralChamados.Web.Dominio;

/// <summary>
/// O que o técnico escreve no relatório de um cliente. Os números e os chamados são calculados na hora.
/// Enquanto não é liberado, só a equipe vê o texto.
/// </summary>
public class RelatorioMensal
{
    public int Id { get; private set; }
    public int ClienteId { get; private set; }
    public DateOnly Mes { get; private set; }
    public string Recomendacoes { get; private set; } = "";
    public DateTime? LiberadoEm { get; private set; }

    private RelatorioMensal() { } // usado pelo Entity Framework

    public RelatorioMensal(int clienteId, DateOnly mes)
    {
        ClienteId = clienteId;
        Mes = new DateOnly(mes.Year, mes.Month, 1);
    }

    /// <summary>Mudar o texto volta para rascunho, para o cliente só ver o que foi revisado.</summary>
    public void Escrever(string? recomendacoes)
    {
        var texto = recomendacoes?.Trim() ?? "";
        if (texto == Recomendacoes)
            return;
        Recomendacoes = texto;
        LiberadoEm = null;
    }

    public void Liberar(DateTime agora) => LiberadoEm = agora;
}
