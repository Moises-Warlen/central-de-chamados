namespace CentralChamados.Web.Dominio;

public class Comentario
{
    public int Id { get; private set; }
    public int ChamadoId { get; private set; }
    public string AutorId { get; private set; } = "";
    public Usuario? Autor { get; private set; }
    public string Texto { get; private set; } = "";
    public DateTime CriadoEm { get; private set; }

    private Comentario() { } // usado pelo Entity Framework

    internal Comentario(string autorId, string texto, DateTime agora)
    {
        AutorId = autorId;
        Texto = texto.Trim();
        CriadoEm = agora;
    }
}
