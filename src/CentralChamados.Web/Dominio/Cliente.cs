namespace CentralChamados.Web.Dominio;

/// <summary>Empresa ou pessoa atendida. Pode ter várias contas de acesso.</summary>
public class Cliente
{
    public int Id { get; private set; }
    public string Nome { get; private set; } = "";
    public string? Email { get; private set; }
    public string? Telefone { get; private set; }
    public string? Endereco { get; private set; }
    public string? Observacoes { get; private set; }
    public bool Ativo { get; private set; } = true;
    public DateTime CriadoEm { get; private set; }

    private Cliente() { } // usado pelo Entity Framework

    public Cliente(string nome, DateTime agora)
    {
        Nome = nome.Trim();
        CriadoEm = agora;
    }

    public void Editar(string nome, string? email, string? telefone, string? endereco, string? observacoes)
    {
        if (string.IsNullOrWhiteSpace(nome))
            throw new RegraDeNegocioException("Informe o nome do cliente.");

        Nome = nome.Trim();
        Email = Limpar(email);
        Telefone = Limpar(telefone);
        Endereco = Limpar(endereco);
        Observacoes = Limpar(observacoes);
    }

    public void Ativar() => Ativo = true;

    /// <summary>Um cliente inativo não entra no sistema, mas o histórico continua guardado.</summary>
    public void Desativar() => Ativo = false;

    /// <summary>Apaga os dados pessoais do cadastro e mantém o histórico de chamados. Não tem volta.</summary>
    public void Anonimizar()
    {
        Editar($"Cliente removido {Id}", null, null, null, null);
        Desativar();
    }

    private static string? Limpar(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();
}
