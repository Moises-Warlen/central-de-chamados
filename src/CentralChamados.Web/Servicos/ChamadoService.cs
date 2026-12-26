using System.Linq.Expressions;
using CentralChamados.Web.Dados;
using CentralChamados.Web.Dominio;
using CentralChamados.Web.Infra;
using Microsoft.EntityFrameworkCore;

namespace CentralChamados.Web.Servicos;

/// <summary>
/// Casos de uso dos chamados. É usado pelas telas e pela API, para as duas seguirem as mesmas regras.
/// </summary>
public class ChamadoService(AppDbContext db, TimeProvider relogio, Demonstracao demonstracao, AvisoService avisos)
{
    public const int ItensPorPagina = 10;

    private DateTime Agora => relogio.GetUtcNow().UtcDateTime;

    /// <summary>O técnico vê todos os chamados. O cliente só vê os da própria empresa, enquanto ela estiver ativa.</summary>
    private IQueryable<Chamado> VisiveisPara(UsuarioAtual usuario) =>
        usuario.EhTecnico
            ? db.Chamados
            : db.Chamados.Where(c => c.ClienteId == usuario.ClienteId && c.Cliente!.Ativo);

    public async Task<PaginaDeChamados> ListarAsync(UsuarioAtual usuario, FiltroChamados filtro)
    {
        var visiveis = VisiveisPara(usuario).AsNoTracking();

        var totalPorStatus = await visiveis
            .GroupBy(c => c.Status)
            .Select(g => new { Status = g.Key, Total = g.Count() })
            .ToDictionaryAsync(g => g.Status, g => g.Total);

        var consulta = Filtrar(visiveis, usuario, filtro);
        var total = await consulta.CountAsync();
        var totalPaginas = Math.Max(1, (int)Math.Ceiling(total / (double)ItensPorPagina));
        var pagina = Math.Clamp(filtro.Pagina, 1, totalPaginas);

        var itens = await Resumir(Ordenar(consulta, filtro.Ordem)
                .Skip((pagina - 1) * ItensPorPagina)
                .Take(ItensPorPagina))
            .ToListAsync();

        return new PaginaDeChamados(itens, total, pagina, totalPaginas, totalPorStatus);
    }

    private static IQueryable<Chamado> Filtrar(IQueryable<Chamado> consulta, UsuarioAtual usuario, FiltroChamados filtro)
    {
        if (filtro.Status is not null)
            consulta = consulta.Where(c => c.Status == filtro.Status);
        if (filtro.SoEmAberto)
            consulta = consulta.Where(EmAberto);
        if (filtro.Prioridade is not null)
            consulta = consulta.Where(c => c.Prioridade == filtro.Prioridade);
        if (filtro.ClienteId is not null)
            consulta = consulta.Where(c => c.ClienteId == filtro.ClienteId);

        consulta = filtro.TecnicoId switch
        {
            null or "" => consulta,
            FiltroChamados.Eu => consulta.Where(c => c.TecnicoId == usuario.Id),
            FiltroChamados.Ninguem => consulta.Where(c => c.TecnicoId == null),
            var id => consulta.Where(c => c.TecnicoId == id)
        };

        if (filtro.De is { } de)
        {
            var inicio = de.InicioDoDiaEmUtc();
            consulta = consulta.Where(c => c.AbertoEm >= inicio);
        }
        if (filtro.Ate is { } ate && ate < DateOnly.MaxValue)
        {
            var fim = ate.AddDays(1).InicioDoDiaEmUtc();
            consulta = consulta.Where(c => c.AbertoEm < fim);
        }

        if (!string.IsNullOrWhiteSpace(filtro.Busca))
        {
            var busca = filtro.Busca.Trim();
            int? numero = int.TryParse(busca.TrimStart('#'), out var n) ? n : null;
            consulta = consulta.Where(c =>
                c.Titulo.Contains(busca) || c.Cliente!.Nome.Contains(busca) || c.Id == numero);
        }
        return consulta;
    }

    private static IQueryable<Chamado> Ordenar(IQueryable<Chamado> consulta, OrdemDaLista ordem) => ordem switch
    {
        OrdemDaLista.Recentes => consulta.OrderByDescending(c => c.Id),
        OrdemDaLista.Antigos => consulta.OrderBy(c => c.Id),
        _ => consulta // primeiro os que ainda precisam de atendimento, do mais urgente para o menos
            .OrderBy(c => c.Status == StatusChamado.Concluido || c.Status == StatusChamado.Cancelado)
            .ThenByDescending(c => c.Prioridade)
            .ThenBy(c => c.Id)
    };

    private static readonly Expression<Func<Chamado, bool>> EmAberto =
        c => c.Status != StatusChamado.Concluido && c.Status != StatusChamado.Cancelado;

    private static IQueryable<ChamadoResumo> Resumir(IQueryable<Chamado> consulta) =>
        consulta.Select(c => new ChamadoResumo(
            c.Id, c.Titulo, c.Prioridade, c.Status,
            c.Cliente!.Nome, c.Tecnico!.NomeCompleto, c.AbertoEm, c.Comentarios.Count, c.Anexos.Count));

    /// <summary>Números, gráfico e listas da primeira tela, sempre com o que esta pessoa pode ver.</summary>
    public async Task<Painel> MontarPainelAsync(UsuarioAtual usuario)
    {
        const int dias = 14;
        var visiveis = VisiveisPara(usuario).AsNoTracking();
        var primeiroDia = relogio.HojeEmBrasilia().AddDays(1 - dias);
        var inicio = primeiroDia.InicioDoDiaEmUtc();
        var ha30Dias = Agora.AddDays(-30);

        var porStatus = await visiveis.GroupBy(c => c.Status)
            .Select(g => new { g.Key, Total = g.Count() })
            .ToDictionaryAsync(g => g.Key, g => g.Total);

        // Traz só as datas. O dia é calculado aqui porque depende do horário de Brasília.
        var abertos = await visiveis.Where(c => c.AbertoEm >= inicio).Select(c => c.AbertoEm).ToListAsync();
        var concluidos = await visiveis
            .Where(c => c.Status == StatusChamado.Concluido && c.EncerradoEm >= inicio)
            .Select(c => c.EncerradoEm!.Value).ToListAsync();
        var abertosPorDia = abertos.CountBy(d => d.DiaEmBrasilia()).ToDictionary();
        var concluidosPorDia = concluidos.CountBy(d => d.DiaEmBrasilia()).ToDictionary();

        return new Painel(
            porStatus.GetValueOrDefault(StatusChamado.Aberto) + porStatus.GetValueOrDefault(StatusChamado.Reaberto),
            porStatus.GetValueOrDefault(StatusChamado.EmAndamento),
            porStatus.GetValueOrDefault(StatusChamado.AguardandoCliente),
            await visiveis.Where(EmAberto).CountAsync(c => c.Prioridade == Prioridade.Critica),
            await visiveis.CountAsync(c => c.Status == StatusChamado.Concluido && c.EncerradoEm >= ha30Dias),
            Enumerable.Range(0, dias).Select(primeiroDia.AddDays)
                .Select(d => new DiaDoPainel(d, abertosPorDia.GetValueOrDefault(d), concluidosPorDia.GetValueOrDefault(d)))
                .ToList(),
            await Resumir(Ordenar(visiveis.Where(EmAberto), OrdemDaLista.Urgencia).Take(6)).ToListAsync(),
            await visiveis
                .SelectMany(c => c.Historico, (c, e) => new { c.Id, c.Titulo, Evento = e })
                .OrderByDescending(x => x.Evento.CriadoEm).ThenByDescending(x => x.Evento.Id)
                .Take(6)
                .Select(x => new Movimentacao(
                    x.Id, x.Titulo, x.Evento.Autor!.NomeCompleto, x.Evento.Acao, x.Evento.CriadoEm))
                .ToListAsync());
    }

    /// <summary>Retorna null se o chamado não existe ou se o usuário não pode vê-lo.</summary>
    public async Task<ChamadoDetalhe?> ObterAsync(int id, UsuarioAtual usuario) =>
        await VisiveisPara(usuario)
            .AsNoTracking()
            .AsSplitQuery() // uma consulta para cada lista, em vez de repetir linhas
            .Where(c => c.Id == id)
            .Select(c => new ChamadoDetalhe(
                c.Id, c.Titulo, c.Descricao, c.Prioridade, c.Tipo, c.Status,
                c.ClienteId, c.Cliente!.Nome, c.AbertoPor!.NomeCompleto, c.TecnicoId, c.Tecnico!.NomeCompleto,
                c.AbertoEm, c.EncerradoEm, c.Solucao, c.MinutosTrabalhados,
                c.Comentarios.OrderBy(m => m.Id)
                    .Select(m => new ComentarioDetalhe(
                        m.Autor!.NomeCompleto, m.Autor.ClienteId == null, m.Texto, m.CriadoEm))
                    .ToList(),
                c.Anexos.OrderBy(a => a.Id)
                    .Select(a => new AnexoDetalhe(a.Id, a.Nome, a.Tipo, a.Tamanho, a.Autor!.NomeCompleto, a.CriadoEm))
                    .ToList(),
                c.Historico.OrderByDescending(e => e.Id)
                    .Select(e => new EventoDetalhe(e.Autor!.NomeCompleto, e.Acao, e.Detalhe, e.CriadoEm))
                    .ToList()))
            .FirstOrDefaultAsync();

    /// <summary>O arquivo só sai para quem pode ver o chamado dele.</summary>
    public Task<ArquivoDoAnexo?> BaixarAnexoAsync(int id, int anexoId, UsuarioAtual usuario) =>
        VisiveisPara(usuario).Where(c => c.Id == id)
            .SelectMany(c => c.Anexos).Where(a => a.Id == anexoId)
            .Select(a => new ArquivoDoAnexo(a.Nome, a.Tipo, a.Conteudo))
            .FirstOrDefaultAsync();

    /// <summary>O cliente abre para a própria empresa. O técnico escolhe o cliente, como em um pedido por telefone.</summary>
    public async Task<int> AbrirAsync(
        UsuarioAtual usuario, string titulo, string descricao, Prioridade prioridade, int? clienteEscolhido = null,
        TipoDeProblema tipo = TipoDeProblema.Outro)
    {
        var clienteId = usuario.EhTecnico ? clienteEscolhido : usuario.ClienteId;
        if (!await db.Clientes.AnyAsync(c => c.Id == clienteId && c.Ativo))
            throw new RegraDeNegocioException("Escolha um cliente ativo.");

        var chamado = new Chamado(titulo, descricao, prioridade, clienteId!.Value, usuario.Id, Agora, tipo);
        db.Chamados.Add(chamado);
        var enviarEmails = await avisos.PrepararAsync(chamado, usuario.Id, "abriu um chamado novo");
        await db.SaveChangesAsync();
        enviarEmails();
        return chamado.Id;
    }

    // Os métodos abaixo retornam false quando o chamado não existe para este usuário.

    public Task<bool> EditarAsync(
        int id, UsuarioAtual usuario, string titulo, string descricao, Prioridade prioridade, TipoDeProblema? tipo = null) =>
        AlterarAsync(id, usuario, c => c.Editar(usuario.Id, usuario.EhTecnico, titulo, descricao, prioridade, Agora, tipo));

    public Task<bool> AssumirAsync(int id, UsuarioAtual usuario) =>
        AlterarAsync(id, usuario, c => c.Assumir(usuario.Id, Agora), "assumiu o chamado");

    public async Task<bool> TransferirAsync(int id, UsuarioAtual usuario, string novoTecnicoId)
    {
        // Confere no banco se a pessoa ainda é da equipe.
        var nome = await db.Tecnicos().Where(u => u.Id == novoTecnicoId).Select(u => u.NomeCompleto).FirstOrDefaultAsync()
            ?? throw new RegraDeNegocioException("Escolha um técnico da equipe.");
        return await AlterarAsync(id, usuario, c => c.Transferir(usuario.Id, novoTecnicoId, nome, Agora), $"transferiu o chamado para {nome}");
    }

    public Task<bool> AguardarClienteAsync(int id, UsuarioAtual usuario, string pergunta) =>
        AlterarAsync(id, usuario, c => c.AguardarCliente(usuario.Id, pergunta, Agora), "fez uma pergunta");

    public Task<bool> RetomarAsync(int id, UsuarioAtual usuario) =>
        AlterarAsync(id, usuario, c => c.Retomar(usuario.Id, Agora));

    public Task<bool> ReabrirAsync(int id, UsuarioAtual usuario, string motivo) =>
        AlterarAsync(id, usuario, c => c.Reabrir(usuario.Id, motivo, Agora), "reabriu o chamado");

    public Task<bool> ConcluirAsync(int id, UsuarioAtual usuario, string solucao, int minutos) =>
        AlterarAsync(id, usuario, c => c.Concluir(usuario.Id, solucao, minutos, Agora), "concluiu o chamado");

    public Task<bool> CancelarAsync(int id, UsuarioAtual usuario) =>
        AlterarAsync(id, usuario, c => c.Cancelar(usuario.Id, Agora), "cancelou o chamado");

    public Task<bool> ComentarAsync(int id, UsuarioAtual usuario, string texto) =>
        AlterarAsync(id, usuario, c => c.Comentar(usuario.Id, usuario.EhTecnico, texto, Agora), "respondeu");

    public async Task<bool> AnexarAsync(int id, UsuarioAtual usuario, string nome, byte[] conteudo)
    {
        if (demonstracao.Ativa)
        {
            // Na demonstração pública, ninguém publica arquivos para outros visitantes:
            // o arquivo passa pelas mesmas regras, mas o que fica guardado é uma imagem de exemplo.
            _ = new Anexo(usuario.Id, nome, conteudo, Agora);
            (nome, conteudo) = ("arquivo-de-exemplo.png", DadosFicticios.ImagemDeExemplo);
        }

        var quantos = await VisiveisPara(usuario).Where(c => c.Id == id).Select(c => c.Anexos.Count).FirstOrDefaultAsync();
        return await AlterarAsync(id, usuario, c => c.Anexar(usuario.Id, nome, conteudo, quantos, Agora));
    }

    public async Task<IReadOnlyDictionary<string, string>> ListarTecnicosAsync() =>
        await db.Tecnicos().OrderBy(u => u.NomeCompleto).ToDictionaryAsync(u => u.Id, u => u.NomeCompleto);

    /// <summary>Busca o chamado, aplica a mudança e salva. Com um texto de aviso, avisa também os interessados.</summary>
    private async Task<bool> AlterarAsync(int id, UsuarioAtual usuario, Action<Chamado> mudanca, string? aviso = null)
    {
        var chamado = await VisiveisPara(usuario).FirstOrDefaultAsync(c => c.Id == id);
        if (chamado is null)
            return false;

        mudanca(chamado);
        var enviarEmails = aviso is null ? null : await avisos.PrepararAsync(chamado, usuario.Id, aviso);

        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new RegraDeNegocioException("Outra pessoa alterou este chamado agora. Confira os dados e tente de novo.");
        }

        enviarEmails?.Invoke();
        return true;
    }
}
