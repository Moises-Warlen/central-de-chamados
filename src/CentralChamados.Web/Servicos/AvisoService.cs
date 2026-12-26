using CentralChamados.Web.Dados;
using CentralChamados.Web.Dominio;
using CentralChamados.Web.Email;
using Microsoft.EntityFrameworkCore;

namespace CentralChamados.Web.Servicos;

/// <summary>
/// Avisa quem precisa saber de uma mudança: o técnico responsável, ou a equipe toda enquanto
/// ninguém assumiu, e as pessoas do cliente. Quem fez a mudança não recebe aviso.
/// </summary>
public class AvisoService(
    AppDbContext db, TimeProvider relogio, FilaDeEmail fila, IEnviadorDeEmail email, IConfiguration configuracao)
{
    public const int Maximo = 30;

    private record Destinatario(string Id, string Nome, string? Email, bool EmailConfirmado);

    /// <summary>Prepara os avisos, que são salvos junto com o chamado. Devolve o envio dos e-mails, para depois de salvar.</summary>
    public async Task<Action> PrepararAsync(Chamado chamado, string autorId, string acao)
    {
        var equipe = db.Tecnicos().Where(u => chamado.TecnicoId == null || u.Id == chamado.TecnicoId);
        var doCliente = db.Users.Where(u => u.ClienteId == chamado.ClienteId && u.Cliente!.Ativo);

        var destinatarios = await equipe.Concat(doCliente)
            .Where(u => u.Id != autorId)
            .Select(u => new Destinatario(u.Id, u.NomeCompleto, u.Email, u.EmailConfirmed))
            .ToListAsync();

        var agora = relogio.GetUtcNow().UtcDateTime;
        db.Avisos.AddRange(destinatarios.Select(d => new Aviso(d.Id, chamado, autorId, acao, agora)));

        if (!email.Configurado)
            return () => { };

        var autor = await db.Users.Where(u => u.Id == autorId).Select(u => u.NomeCompleto).FirstAsync();
        return () =>
        {
            var link = $"{configuracao["Site:Endereco"]!.TrimEnd('/')}/Chamados/Detalhes/{chamado.Id}";
            foreach (var d in destinatarios.Where(d => d.EmailConfirmado))
                fila.Adicionar(Mensagens.Aviso(d.Email!, d.Nome, $"{autor} {acao}", chamado, link));
        };
    }

    public Task<int> ContarNaoLidosAsync(UsuarioAtual usuario) =>
        db.Avisos.CountAsync(a => a.UsuarioId == usuario.Id && !a.Lido);

    public Task<List<AvisoResumo>> ListarAsync(UsuarioAtual usuario, int quantos = Maximo) =>
        db.Avisos.AsNoTracking()
            .Where(a => a.UsuarioId == usuario.Id)
            .OrderByDescending(a => a.Id)
            .Take(quantos)
            .Select(a => new AvisoResumo(
                a.Id, a.ChamadoId, a.Chamado!.Titulo, a.Autor!.NomeCompleto, a.Acao, a.CriadoEm, a.Lido))
            .ToListAsync();

    /// <summary>Marca como lidos os avisos de um chamado ou, sem o número, todos.</summary>
    public Task MarcarComoLidosAsync(UsuarioAtual usuario, int? chamadoId = null) =>
        db.Avisos
            .Where(a => a.UsuarioId == usuario.Id && !a.Lido && (chamadoId == null || a.ChamadoId == chamadoId))
            .ExecuteUpdateAsync(a => a.SetProperty(x => x.Lido, true));
}
