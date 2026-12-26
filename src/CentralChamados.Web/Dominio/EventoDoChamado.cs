namespace CentralChamados.Web.Dominio;

/// <summary>Uma linha do histórico: quem fez, o quê e quando. Só é criada pela classe Chamado e nunca é alterada.</summary>
public class EventoDoChamado
{
    public int Id { get; private set; }
    public int ChamadoId { get; private set; }
    public string AutorId { get; private set; } = "";
    public Usuario? Autor { get; private set; }
    public string Acao { get; private set; } = "";
    public string? Detalhe { get; private set; }
    public DateTime CriadoEm { get; private set; }

    private EventoDoChamado() { } // usado pelo Entity Framework

    internal EventoDoChamado(string autorId, string acao, string? detalhe, DateTime agora)
    {
        AutorId = autorId;
        Acao = acao;
        Detalhe = detalhe;
        CriadoEm = agora;
    }
}
