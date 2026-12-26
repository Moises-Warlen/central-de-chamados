namespace CentralChamados.Web.Dominio;

/// <summary>
/// Pedido de atendimento. Os dados só mudam pelos métodos abaixo,
/// então nenhuma tela consegue pular uma regra ou deixar de registrar o histórico.
/// </summary>
public class Chamado
{
    private readonly List<Comentario> _comentarios = [];
    private readonly List<EventoDoChamado> _historico = [];
    private readonly List<Anexo> _anexos = [];

    public int Id { get; private set; }
    public string Titulo { get; private set; } = "";
    public string Descricao { get; private set; } = "";
    public Prioridade Prioridade { get; private set; }
    public TipoDeProblema Tipo { get; private set; }
    public StatusChamado Status { get; private set; }

    public int ClienteId { get; private set; }
    public Cliente? Cliente { get; private set; }
    public string AbertoPorId { get; private set; } = "";
    public Usuario? AbertoPor { get; private set; }
    public string? TecnicoId { get; private set; }
    public Usuario? Tecnico { get; private set; }

    public DateTime AbertoEm { get; private set; }
    public DateTime? EncerradoEm { get; private set; }

    // Preenchidos na conclusão. São a base da ordem de serviço.
    public string? Solucao { get; private set; }
    public int? MinutosTrabalhados { get; private set; }

    public IReadOnlyCollection<Comentario> Comentarios => _comentarios;
    public IReadOnlyCollection<EventoDoChamado> Historico => _historico;
    public IReadOnlyCollection<Anexo> Anexos => _anexos;

    public bool Encerrado => Status is StatusChamado.Concluido or StatusChamado.Cancelado;
    private bool NaFila => Status is StatusChamado.Aberto or StatusChamado.Reaberto;
    private bool EmAtendimento => Status is StatusChamado.EmAndamento or StatusChamado.AguardandoCliente;

    private Chamado() { } // usado pelo Entity Framework

    public Chamado(
        string titulo, string descricao, Prioridade prioridade, int clienteId, string abertoPorId, DateTime agora,
        TipoDeProblema tipo = TipoDeProblema.Outro)
    {
        Titulo = titulo.Trim();
        Descricao = descricao.Trim();
        Prioridade = prioridade;
        Tipo = tipo;
        ClienteId = clienteId;
        AbertoPorId = abertoPorId;
        AbertoEm = agora;
        Status = StatusChamado.Aberto;
        Registrar(abertoPorId, "abriu o chamado", null, agora);
    }

    /// <summary>O cliente corrige enquanto está aberto. O técnico corrige até o encerramento.</summary>
    public void Editar(
        string autorId, bool ehTecnico, string titulo, string descricao, Prioridade prioridade, DateTime agora,
        TipoDeProblema? tipo = null)
    {
        if (Encerrado)
            throw new RegraDeNegocioException("O chamado está encerrado e não pode ser alterado.");
        if (!ehTecnico && Status != StatusChamado.Aberto)
            throw new RegraDeNegocioException("O atendimento já começou. Escreva a correção em um comentário.");

        titulo = titulo.Trim();
        descricao = descricao.Trim();

        // O histórico guarda o valor antigo, porque o novo já aparece no chamado.
        if (titulo != Titulo)
            Registrar(autorId, "mudou o título", $"Antes: {Titulo}", agora);
        if (descricao != Descricao)
            Registrar(autorId, "mudou a descrição", $"Antes: {Descricao}", agora);
        if (prioridade != Prioridade)
            Registrar(autorId, $"mudou a prioridade de {Prioridade.Nome()} para {prioridade.Nome()}", null, agora);
        if (tipo is { } novoTipo && novoTipo != Tipo)
        {
            Registrar(autorId, $"mudou o tipo para {novoTipo.Nome()}", $"Antes: {Tipo.Nome()}", agora);
            Tipo = novoTipo;
        }

        Titulo = titulo;
        Descricao = descricao;
        Prioridade = prioridade;
    }

    public void Assumir(string tecnicoId, DateTime agora)
    {
        if (!NaFila)
            throw new RegraDeNegocioException("Só é possível assumir um chamado aberto ou reaberto.");

        TecnicoId = tecnicoId;
        MudarStatus(StatusChamado.EmAndamento, tecnicoId, "assumiu o chamado", null, agora);
    }

    /// <summary>Passa o atendimento para outro técnico. Serve para folgas e para quem saiu da equipe.</summary>
    public void Transferir(string autorId, string novoTecnicoId, string nomeDoNovoTecnico, DateTime agora)
    {
        if (!EmAtendimento)
            throw new RegraDeNegocioException("Só é possível transferir um chamado em atendimento.");
        if (novoTecnicoId == TecnicoId)
            throw new RegraDeNegocioException("O chamado já está com esse técnico.");

        TecnicoId = novoTecnicoId;
        Registrar(autorId, $"transferiu para {nomeDoNovoTecnico}", null, agora);
    }

    public void AguardarCliente(string tecnicoId, string pergunta, DateTime agora)
    {
        ExigirResponsavel(tecnicoId);
        if (Status != StatusChamado.EmAndamento)
            throw new RegraDeNegocioException("Só um chamado em andamento pode aguardar o cliente.");

        Comentar(tecnicoId, ehTecnico: true, pergunta, agora);
        MudarStatus(StatusChamado.AguardandoCliente, tecnicoId, "pediu uma resposta do cliente", null, agora);
    }

    public void Retomar(string tecnicoId, DateTime agora)
    {
        ExigirResponsavel(tecnicoId);
        if (Status != StatusChamado.AguardandoCliente)
            throw new RegraDeNegocioException("O chamado não está aguardando o cliente.");

        MudarStatus(StatusChamado.EmAndamento, tecnicoId, "retomou o atendimento", null, agora);
    }

    public void Concluir(string tecnicoId, string solucao, int minutosTrabalhados, DateTime agora)
    {
        if (!EmAtendimento)
            throw new RegraDeNegocioException("Só é possível concluir um chamado em atendimento.");
        ExigirResponsavel(tecnicoId);
        if (string.IsNullOrWhiteSpace(solucao))
            throw new RegraDeNegocioException("Descreva a solução aplicada.");
        if (minutosTrabalhados <= 0)
            throw new RegraDeNegocioException("Informe o tempo trabalhado.");

        Solucao = solucao.Trim();
        MinutosTrabalhados = (MinutosTrabalhados ?? 0) + minutosTrabalhados; // soma quando foi reaberto
        EncerradoEm = agora;
        MudarStatus(StatusChamado.Concluido, tecnicoId, "concluiu o chamado", $"{minutosTrabalhados} min. {Solucao}", agora);
    }

    public void Cancelar(string autorId, DateTime agora)
    {
        if (Status != StatusChamado.Aberto)
            throw new RegraDeNegocioException("Só é possível cancelar um chamado que ainda não foi assumido.");

        EncerradoEm = agora;
        MudarStatus(StatusChamado.Cancelado, autorId, "cancelou o chamado", null, agora);
    }

    /// <summary>Volta para a fila quando o problema continua. A solução anterior fica no histórico.</summary>
    public void Reabrir(string autorId, string motivo, DateTime agora)
    {
        if (!Encerrado)
            throw new RegraDeNegocioException("Só é possível reabrir um chamado encerrado.");
        if (string.IsNullOrWhiteSpace(motivo))
            throw new RegraDeNegocioException("Explique por que o chamado precisa ser reaberto.");

        EncerradoEm = null;
        Solucao = null;
        TecnicoId = null;
        MudarStatus(StatusChamado.Reaberto, autorId, "reabriu o chamado", $"Motivo: {motivo.Trim()}", agora);
    }

    public void Comentar(string autorId, bool ehTecnico, string texto, DateTime agora)
    {
        if (Encerrado)
            throw new RegraDeNegocioException("O chamado está encerrado. Para continuar, reabra o chamado.");
        if (string.IsNullOrWhiteSpace(texto))
            throw new RegraDeNegocioException("Escreva o comentário.");

        _comentarios.Add(new Comentario(autorId, texto, agora));
        if (!ehTecnico && Status == StatusChamado.AguardandoCliente)
            MudarStatus(StatusChamado.EmAndamento, autorId, "respondeu ao técnico", null, agora);
    }

    public void Anexar(string autorId, string nome, byte[] conteudo, int quantosJaTem, DateTime agora)
    {
        if (Encerrado)
            throw new RegraDeNegocioException("O chamado está encerrado e não recebe arquivos.");
        if (quantosJaTem >= Anexo.MaximoPorChamado)
            throw new RegraDeNegocioException($"O chamado já tem {Anexo.MaximoPorChamado} arquivos.");

        var anexo = new Anexo(autorId, nome, conteudo, agora);
        _anexos.Add(anexo);
        Registrar(autorId, "anexou um arquivo", anexo.Nome, agora);
    }

    private void ExigirResponsavel(string tecnicoId)
    {
        if (TecnicoId != tecnicoId)
            throw new RegraDeNegocioException("Só o técnico responsável pode fazer isso.");
    }

    private void MudarStatus(StatusChamado novo, string autorId, string acao, string? detalhe, DateTime agora)
    {
        Status = novo;
        Registrar(autorId, acao, detalhe, agora);
    }

    private void Registrar(string autorId, string acao, string? detalhe, DateTime agora) =>
        _historico.Add(new EventoDoChamado(autorId, acao, detalhe, agora));
}
