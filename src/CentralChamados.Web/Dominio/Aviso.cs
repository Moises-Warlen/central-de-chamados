namespace CentralChamados.Web.Dominio;

/// <summary>Aviso do sino. Cada pessoa interessada recebe o seu, e ele fica como lido quando ela abre o chamado.</summary>
public class Aviso
{
    public int Id { get; private set; }
    public string UsuarioId { get; private set; } = "";
    public int ChamadoId { get; private set; }
    public Chamado? Chamado { get; private set; }
    public string AutorId { get; private set; } = "";
    public Usuario? Autor { get; private set; }
    public string Acao { get; private set; } = "";
    public DateTime CriadoEm { get; private set; }
    public bool Lido { get; private set; }

    private Aviso() { } // usado pelo Entity Framework

    public Aviso(string usuarioId, Chamado chamado, string autorId, string acao, DateTime agora)
    {
        UsuarioId = usuarioId;
        Chamado = chamado;
        AutorId = autorId;
        Acao = acao;
        CriadoEm = agora;
    }
}
