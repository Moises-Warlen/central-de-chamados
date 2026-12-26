namespace CentralChamados.Web.Dominio;

/// <summary>Arquivo de um chamado. O conteúdo fica no banco, então entra no mesmo backup.</summary>
public class Anexo
{
    public const int TamanhoMaximo = 5 * 1024 * 1024;
    public const int MaximoPorChamado = 10;

    // O tipo é conferido pelos primeiros bytes. A extensão sozinha pode mentir.
    private static readonly (string[] Extensoes, string Tipo, byte[] Assinatura)[] TiposAceitos =
    [
        ([".jpg", ".jpeg"], "image/jpeg", [0xFF, 0xD8, 0xFF]),
        ([".png"], "image/png", [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]),
        ([".pdf"], "application/pdf", "%PDF-"u8.ToArray())
    ];

    public int Id { get; private set; }
    public int ChamadoId { get; private set; }
    public string AutorId { get; private set; } = "";
    public Usuario? Autor { get; private set; }
    public string Nome { get; private set; } = "";
    public string Tipo { get; private set; } = "";
    public int Tamanho { get; private set; }
    public byte[] Conteudo { get; private set; } = [];
    public DateTime CriadoEm { get; private set; }

    private Anexo() { } // usado pelo Entity Framework

    internal Anexo(string autorId, string nome, byte[] conteudo, DateTime agora)
    {
        if (conteudo.Length == 0)
            throw new RegraDeNegocioException("O arquivo está vazio.");
        if (conteudo.Length > TamanhoMaximo)
            throw new RegraDeNegocioException("O arquivo passa de 5 MB.");

        // Alguns navegadores enviam o caminho inteiro. Guardamos só o nome, sem caracteres de controle.
        nome = string.Concat(nome.Split('/', '\\').Last().Where(c => !char.IsControl(c))).Trim();
        var extensao = Path.GetExtension(nome).ToLowerInvariant();
        var tipo = TiposAceitos.FirstOrDefault(t =>
            t.Extensoes.Contains(extensao) && conteudo.AsSpan().StartsWith(t.Assinatura)).Tipo;

        AutorId = autorId;
        Tipo = tipo ?? throw new RegraDeNegocioException("Envie uma imagem JPG ou PNG, ou um PDF.");
        Nome = nome.Length <= 120 ? nome : nome[..(120 - extensao.Length)] + extensao;
        Tamanho = conteudo.Length;
        Conteudo = conteudo;
        CriadoEm = agora;
    }
}
