using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using CentralChamados.Web.Dominio;

namespace CentralChamados.Web.Servicos;

/// <summary>Quem está fazendo a ação. Evita que o serviço dependa do HttpContext.</summary>
public record UsuarioAtual(string Id, bool EhTecnico, int? ClienteId = null);

/// <summary>Uma página de qualquer lista.</summary>
public record Pagina<T>(IReadOnlyList<T> Itens, int Total, int Numero, int TotalPaginas);

public enum OrdemDaLista
{
    [Display(Name = "Mais urgentes")] Urgencia,
    [Display(Name = "Mais recentes")] Recentes,
    [Display(Name = "Mais antigos")] Antigos
}

/// <summary>Filtros da lista. TecnicoId aceita também "eu" e "ninguem".</summary>
public record FiltroChamados(
    StatusChamado? Status = null, string? Busca = null, int Pagina = 1,
    Prioridade? Prioridade = null, int? ClienteId = null, string? TecnicoId = null,
    DateOnly? De = null, DateOnly? Ate = null,
    bool SoEmAberto = false, OrdemDaLista Ordem = OrdemDaLista.Urgencia)
{
    public const string Eu = "eu";
    public const string Ninguem = "ninguem";

    [JsonIgnore]
    public bool TemFiltroAvancado =>
        Prioridade is not null || ClienteId is not null || !string.IsNullOrEmpty(TecnicoId)
        || De is not null || Ate is not null;
}

public record ChamadoResumo(
    int Id, string Titulo, Prioridade Prioridade, StatusChamado Status,
    string Cliente, string? Tecnico, DateTime AbertoEm, int Comentarios, int Anexos);

public record PaginaDeChamados(
    IReadOnlyList<ChamadoResumo> Itens, int Total, int Pagina, int TotalPaginas,
    IReadOnlyDictionary<StatusChamado, int> TotalPorStatus);

public record ComentarioDetalhe(string Autor, bool DaEquipe, string Texto, DateTime CriadoEm);

public record EventoDetalhe(string Autor, string Acao, string? Detalhe, DateTime CriadoEm);

public record AnexoDetalhe(int Id, string Nome, string Tipo, int Tamanho, string Autor, DateTime CriadoEm)
{
    [JsonIgnore]
    public bool EhImagem => Tipo.StartsWith("image/");
}

public record ArquivoDoAnexo(string Nome, string Tipo, byte[] Conteudo);

public record ChamadoDetalhe(
    int Id, string Titulo, string Descricao, Prioridade Prioridade, TipoDeProblema Tipo, StatusChamado Status,
    int ClienteId, string Cliente, string AbertoPor, string? TecnicoId, string? Tecnico,
    DateTime AbertoEm, DateTime? EncerradoEm, string? Solucao, int? MinutosTrabalhados,
    IReadOnlyList<ComentarioDetalhe> Comentarios, IReadOnlyList<AnexoDetalhe> Anexos,
    IReadOnlyList<EventoDetalhe> Historico);

public record ClienteResumo(int Id, string Nome, string? Email, string? Telefone, bool Ativo, int ChamadosEmAberto);

public record ContaDeAcesso(string Id, string Nome, string Email, bool JaCriouSenha);

public record ClienteDetalhe(
    int Id, string Nome, string? Email, string? Telefone, string? Endereco, string? Observacoes,
    bool Ativo, DateTime CriadoEm, int TotalDeChamados, IReadOnlyList<ContaDeAcesso> Contas);

public record LinhaDoRelatorio(string Nome, int Concluidos, int MinutosTrabalhados);

public record Relatorio(
    DateOnly De, DateOnly Ate, int Abertos, int Concluidos, int Cancelados,
    int MinutosTrabalhados, double? HorasAteConcluir,
    IReadOnlyList<LinhaDoRelatorio> PorCliente, IReadOnlyList<LinhaDoRelatorio> PorTecnico,
    IReadOnlyList<LinhaDoRelatorio> PorPrioridade, Rankings Rankings);

public record Posicao(string Nome, int Total, string? Detalhe = null);

/// <summary>Do primeiro para o último colocado.</summary>
public record Rankings(IReadOnlyList<Posicao> Clientes, IReadOnlyList<Posicao> Tecnicos, IReadOnlyList<Posicao> Problemas);

public record Atendimento(
    int Id, string Titulo, string Problema, string? Solucao, int Minutos, StatusChamado Status, DateTime? EncerradoEm)
{
    public bool Resolvido => Status == StatusChamado.Concluido;
}

public record Mensal(
    int ClienteId, string Cliente, string? EmailDoCliente, DateOnly Mes,
    Relatorio Numeros, IReadOnlyList<Atendimento> Atendimentos, string Recomendacoes, DateTime? LiberadoEm);

public record AvisoResumo(int Id, int ChamadoId, string Titulo, string Autor, string Acao, DateTime CriadoEm, bool Lido);

public record Sino(int NaoLidos, IReadOnlyList<AvisoResumo> Avisos);

public record DiaDoPainel(DateOnly Dia, int Abertos, int Concluidos);

public record Movimentacao(int ChamadoId, string Titulo, string Autor, string Acao, DateTime CriadoEm);

public record Painel(
    int NaFila, int EmAndamento, int AguardandoCliente, int UrgentesEmAberto, int ConcluidosEm30Dias,
    IReadOnlyList<DiaDoPainel> Dias, IReadOnlyList<ChamadoResumo> Atencao, IReadOnlyList<Movimentacao> Movimentacoes,
    Rankings? Rankings = null);

public record LinhaExportada(
    int Id, string Titulo, string Cliente, string? Tecnico, TipoDeProblema Tipo, Prioridade Prioridade, StatusChamado Status,
    DateTime AbertoEm, DateTime? EncerradoEm, int? MinutosTrabalhados);
