using CentralChamados.Web.Dados;
using CentralChamados.Web.Dominio;
using CentralChamados.Web.Infra;
using Microsoft.EntityFrameworkCore;

namespace CentralChamados.Web.Servicos;

/// <summary>Números de um período. As datas são do horário de Brasília, e o último dia entra inteiro.</summary>
public class RelatorioService(AppDbContext db)
{
    public const int MaximoDeDias = 366;

    public async Task<Relatorio> GerarAsync(UsuarioAtual usuario, DateOnly de, DateOnly ate, int? clienteId = null)
    {
        var (inicio, fim) = Limites(de, ate);

        var chamados = VisiveisPara(usuario, clienteId);

        var abertos = await chamados.CountAsync(c => c.AbertoEm >= inicio && c.AbertoEm < fim);
        var cancelados = await chamados.CountAsync(c =>
            c.Status == StatusChamado.Cancelado && c.EncerradoEm >= inicio && c.EncerradoEm < fim);

        // Traz só as colunas necessárias. O período tem no máximo um ano, então a soma pode ser feita aqui.
        var concluidos = await chamados
            .Where(c => c.Status == StatusChamado.Concluido && c.EncerradoEm >= inicio && c.EncerradoEm < fim)
            .Select(c => new
            {
                c.ClienteId, Cliente = c.Cliente!.Nome,
                c.TecnicoId, Tecnico = c.Tecnico!.NomeCompleto,
                c.Prioridade, c.AbertoEm, EncerradoEm = c.EncerradoEm!.Value, Minutos = c.MinutosTrabalhados ?? 0
            })
            .ToListAsync();

        return new Relatorio(
            de, ate, abertos, concluidos.Count, cancelados,
            concluidos.Sum(c => c.Minutos),
            concluidos.Count == 0 ? null : concluidos.Average(c => (c.EncerradoEm - c.AbertoEm).TotalHours),
            Ordenar(concluidos.GroupBy(c => c.ClienteId)
                .Select(g => new LinhaDoRelatorio(g.First().Cliente, g.Count(), g.Sum(c => c.Minutos)))),
            !usuario.EhTecnico ? [] : Ordenar(concluidos.GroupBy(c => c.TecnicoId)
                .Select(g => new LinhaDoRelatorio(g.First().Tecnico, g.Count(), g.Sum(c => c.Minutos)))),
            concluidos.GroupBy(c => c.Prioridade).OrderByDescending(g => g.Key)
                .Select(g => new LinhaDoRelatorio(g.Key.Nome(), g.Count(), g.Sum(c => c.Minutos))).ToList(),
            await MontarRankingsAsync(usuario, de, ate, clienteId));
    }

    /// <summary>Clientes e problemas contam os chamados abertos no período. Técnicos contam os concluídos. O cliente só recebe os problemas.</summary>
    public async Task<Rankings> MontarRankingsAsync(
        UsuarioAtual usuario, DateOnly de, DateOnly ate, int? clienteId = null, int quantos = 10)
    {
        var (inicio, fim) = Limites(de, ate);

        var abertos = await VisiveisPara(usuario, clienteId)
            .Where(c => c.AbertoEm >= inicio && c.AbertoEm < fim)
            .Select(c => new { c.ClienteId, Cliente = c.Cliente!.Nome, c.Tipo })
            .ToListAsync();
        var concluidos = await VisiveisPara(usuario, clienteId)
            .Where(c => c.Status == StatusChamado.Concluido && c.EncerradoEm >= inicio && c.EncerradoEm < fim)
            .Select(c => new { c.TecnicoId, Tecnico = c.Tecnico!.NomeCompleto, c.AbertoEm, EncerradoEm = c.EncerradoEm!.Value })
            .ToListAsync();

        List<Posicao> Primeiros(IEnumerable<Posicao> posicoes) =>
            posicoes.OrderByDescending(p => p.Total).ThenBy(p => p.Nome).Take(quantos).ToList();

        return new Rankings(
            !usuario.EhTecnico ? [] : Primeiros(abertos.GroupBy(c => c.ClienteId).Select(g => new Posicao(g.First().Cliente, g.Count()))),
            !usuario.EhTecnico ? [] : Primeiros(concluidos.GroupBy(c => c.TecnicoId).Select(g => new Posicao(
                g.First().Tecnico, g.Count(),
                $"Média de {((int)g.Average(c => (c.EncerradoEm - c.AbertoEm).TotalMinutes)).EmHoras()} até resolver"))),
            Primeiros(abertos.GroupBy(c => c.Tipo).Select(g => new Posicao(g.Key.Nome(), g.Count()))));
    }

    /// <summary>Chamados abertos no período, para a planilha.</summary>
    public async Task<List<LinhaExportada>> ExportarAsync(
        UsuarioAtual usuario, DateOnly de, DateOnly ate, int? clienteId = null)
    {
        var (inicio, fim) = Limites(de, ate);
        return await VisiveisPara(usuario, clienteId).AsNoTracking()
            .Where(c => c.AbertoEm >= inicio && c.AbertoEm < fim)
            .OrderBy(c => c.Id)
            .Select(c => new LinhaExportada(
                c.Id, c.Titulo, c.Cliente!.Nome, c.Tecnico!.NomeCompleto, c.Tipo, c.Prioridade, c.Status,
                c.AbertoEm, c.EncerradoEm, c.MinutosTrabalhados))
            .ToListAsync();
    }

    /// <summary>Chamados concluídos no período, com problema e solução, e os abertos nele que ainda esperam.</summary>
    public async Task<List<Atendimento>> ListarAtendimentosAsync(UsuarioAtual usuario, DateOnly de, DateOnly ate, int clienteId)
    {
        var (inicio, fim) = Limites(de, ate);
        return await VisiveisPara(usuario, clienteId).AsNoTracking()
            .Where(c => c.Status == StatusChamado.Concluido
                ? c.EncerradoEm >= inicio && c.EncerradoEm < fim
                : c.Status != StatusChamado.Cancelado && c.AbertoEm >= inicio && c.AbertoEm < fim)
            .OrderBy(c => c.EncerradoEm).ThenBy(c => c.Id)
            .Select(c => new Atendimento(
                c.Id, c.Titulo, c.Descricao, c.Solucao, c.MinutosTrabalhados ?? 0, c.Status, c.EncerradoEm))
            .ToListAsync();
    }

    /// <summary>O cliente só alcança a própria empresa. O filtro que ele mandar é ignorado.</summary>
    private IQueryable<Chamado> VisiveisPara(UsuarioAtual usuario, int? clienteId)
    {
        if (!usuario.EhTecnico)
            return db.Chamados.Where(c => c.ClienteId == usuario.ClienteId && c.Cliente!.Ativo);
        return clienteId is null ? db.Chamados : db.Chamados.Where(c => c.ClienteId == clienteId);
    }

    private static (DateTime Inicio, DateTime Fim) Limites(DateOnly de, DateOnly ate)
    {
        if (ate < de)
            throw new RegraDeNegocioException("A data final precisa ser igual ou depois da inicial.");
        if (ate.DayNumber - de.DayNumber >= MaximoDeDias)
            throw new RegraDeNegocioException("Escolha um período de até um ano.");
        return (de.InicioDoDiaEmUtc(), ate.AddDays(1).InicioDoDiaEmUtc());
    }

    private static List<LinhaDoRelatorio> Ordenar(IEnumerable<LinhaDoRelatorio> linhas) =>
        linhas.OrderByDescending(l => l.MinutosTrabalhados).ThenBy(l => l.Nome).ToList();
}
