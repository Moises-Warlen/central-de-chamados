using CentralChamados.Web.Dados;
using CentralChamados.Web.Dominio;
using CentralChamados.Web.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace CentralChamados.Web.Servicos;

/// <summary>Cadastro de clientes. Só os técnicos usam.</summary>
public class ClienteService(
    AppDbContext db, UserManager<Usuario> usuarios, Demonstracao demonstracao, TimeProvider relogio)
{
    public const int ItensPorPagina = 15;

    public async Task<Pagina<ClienteResumo>> ListarAsync(string? busca, int pagina)
    {
        var consulta = db.Clientes.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(busca))
        {
            busca = busca.Trim();
            consulta = consulta.Where(c => c.Nome.Contains(busca) || c.Email!.Contains(busca));
        }

        var total = await consulta.CountAsync();
        var totalPaginas = Math.Max(1, (int)Math.Ceiling(total / (double)ItensPorPagina));
        pagina = Math.Clamp(pagina, 1, totalPaginas);

        var itens = await consulta
            .OrderByDescending(c => c.Ativo).ThenBy(c => c.Nome).ThenBy(c => c.Id)
            .Skip((pagina - 1) * ItensPorPagina)
            .Take(ItensPorPagina)
            .Select(c => new ClienteResumo(
                c.Id, c.Nome, c.Email, c.Telefone, c.Ativo,
                db.Chamados.Count(h => h.ClienteId == c.Id
                    && h.Status != StatusChamado.Concluido && h.Status != StatusChamado.Cancelado)))
            .ToListAsync();

        return new Pagina<ClienteResumo>(itens, total, pagina, totalPaginas);
    }

    public async Task<IReadOnlyDictionary<int, string>> AtivosAsync() =>
        await db.Clientes.Where(c => c.Ativo).OrderBy(c => c.Nome).ToDictionaryAsync(c => c.Id, c => c.Nome);

    public async Task<ClienteDetalhe?> ObterAsync(int id) =>
        await db.Clientes.AsNoTracking()
            .Where(c => c.Id == id)
            .Select(c => new ClienteDetalhe(
                c.Id, c.Nome, c.Email, c.Telefone, c.Endereco, c.Observacoes, c.Ativo, c.CriadoEm,
                db.Chamados.Count(h => h.ClienteId == c.Id),
                db.Users.Where(u => u.ClienteId == c.Id).OrderBy(u => u.NomeCompleto)
                    .Select(u => new ContaDeAcesso(u.Id, u.NomeCompleto, u.Email!, u.PasswordHash != null))
                    .ToList()))
            .FirstOrDefaultAsync();

    public async Task<int> CriarAsync(ClienteForm form)
    {
        var cliente = new Cliente(form.Nome, relogio.GetUtcNow().UtcDateTime);
        cliente.Editar(form.Nome, form.Email, form.Telefone, form.Endereco, form.Observacoes);
        db.Clientes.Add(cliente);
        await db.SaveChangesAsync();
        return cliente.Id;
    }

    // Os métodos abaixo retornam false quando o cliente não existe.

    public async Task<bool> EditarAsync(int id, ClienteForm form)
    {
        if (await db.Clientes.FindAsync(id) is not { } cliente)
            return false;

        cliente.Editar(form.Nome, form.Email, form.Telefone, form.Endereco, form.Observacoes);
        await db.SaveChangesAsync();
        return true;
    }

    public async Task<bool> AtivarAsync(int id)
    {
        if (await db.Clientes.FindAsync(id) is not { } cliente)
            return false;

        cliente.Ativar();
        await db.SaveChangesAsync();
        return true;
    }

    public async Task<bool> DesativarAsync(int id)
    {
        if (await db.Clientes.FindAsync(id) is not { } cliente)
            return false;

        var contas = await ContasQuePodemMudarAsync(id);
        cliente.Desativar();
        await db.SaveChangesAsync();

        foreach (var conta in contas)
            await usuarios.UpdateSecurityStampAsync(conta); // encerra as sessões abertas
        return true;
    }

    /// <summary>Apaga de vez um cliente sem chamados. Com histórico, é preciso desativar ou anonimizar.</summary>
    public async Task<bool> ExcluirAsync(int id)
    {
        if (await db.Clientes.FindAsync(id) is not { } cliente)
            return false;
        if (await db.Chamados.AnyAsync(c => c.ClienteId == id))
            throw new RegraDeNegocioException("Este cliente tem chamados. Desative o cadastro ou apague os dados pessoais.");

        db.Users.RemoveRange(await ContasQuePodemMudarAsync(id));
        db.Clientes.Remove(cliente);
        await db.SaveChangesAsync();
        return true;
    }

    /// <summary>Atende ao pedido de exclusão de dados da LGPD sem perder o histórico de atendimentos.</summary>
    public async Task<bool> AnonimizarAsync(int id)
    {
        if (await db.Clientes.FindAsync(id) is not { } cliente)
            return false;
        if (await db.Chamados.AnyAsync(c => c.ClienteId == id
                && c.Status != StatusChamado.Concluido && c.Status != StatusChamado.Cancelado))
            throw new RegraDeNegocioException("Encerre os chamados deste cliente antes de apagar os dados.");

        foreach (var conta in await ContasQuePodemMudarAsync(id))
        {
            var apelido = $"removido-{Guid.NewGuid():N}";
            conta.NomeCompleto = "Pessoa removida";
            conta.UserName = conta.Email = apelido;
            conta.NormalizedUserName = conta.NormalizedEmail = apelido.ToUpperInvariant();
            conta.PasswordHash = null; // sem senha, a conta não entra mais
            conta.ClienteId = null;
            conta.EmailConfirmed = false;
            conta.SecurityStamp = Guid.NewGuid().ToString();
        }
        db.RelatoriosMensais.RemoveRange(db.RelatoriosMensais.Where(r => r.ClienteId == id)); // o texto pode citar alguém
        cliente.Anonimizar();
        await db.SaveChangesAsync();
        return true;
    }

    private async Task<List<Usuario>> ContasQuePodemMudarAsync(int clienteId)
    {
        var contas = await db.Users.Where(u => u.ClienteId == clienteId).ToListAsync();
        if (demonstracao.Ativa && contas.Count > 0)
            throw new RegraDeNegocioException("Na demonstração, este cliente não pode ser removido. Crie outro para testar.");
        return contas;
    }
}
