using CentralChamados.Web.Dados;
using CentralChamados.Web.Dominio;
using CentralChamados.Web.Email;
using Microsoft.EntityFrameworkCore;

namespace CentralChamados.Web.Servicos;

/// <summary>Relatório de um mês para um cliente, com cada problema, a solução e o tempo gasto.</summary>
public class RelatorioMensalService(
    AppDbContext db, RelatorioService relatorios, IEnviadorDeEmail email, IConfiguration configuracao, TimeProvider relogio)
{
    /// <summary>O cliente sempre recebe o da própria empresa, mesmo que peça outro número. Devolve null se não existe.</summary>
    public async Task<Mensal?> ObterAsync(UsuarioAtual usuario, int? clienteId, DateOnly mes)
    {
        var id = usuario.EhTecnico ? clienteId : usuario.ClienteId;
        var cliente = await db.Clientes.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id);
        if (cliente is null)
            return null;

        var de = new DateOnly(mes.Year, mes.Month, 1);
        var ate = de.AddMonths(1).AddDays(-1);
        var texto = await db.RelatoriosMensais.AsNoTracking().FirstOrDefaultAsync(r => r.ClienteId == id && r.Mes == de);
        var mostrarTexto = usuario.EhTecnico || texto?.LiberadoEm is not null;

        return new Mensal(
            cliente.Id, cliente.Nome, cliente.Email, de,
            await relatorios.GerarAsync(usuario, de, ate, cliente.Id),
            await relatorios.ListarAtendimentosAsync(usuario, de, ate, cliente.Id),
            mostrarTexto ? texto?.Recomendacoes ?? "" : "",
            texto?.LiberadoEm);
    }

    public async Task SalvarAsync(int clienteId, DateOnly mes, string? recomendacoes)
    {
        (await ObterOuCriarAsync(clienteId, mes)).Escrever(recomendacoes);
        await db.SaveChangesAsync();
    }

    /// <summary>Deixa o cliente ver o texto e, se houver servidor de e-mail, envia o relatório. Devolve se enviou.</summary>
    public async Task<bool> LiberarAsync(UsuarioAtual tecnico, int clienteId, DateOnly mes, string? recomendacoes)
    {
        var relatorio = await ObterOuCriarAsync(clienteId, mes);
        relatorio.Escrever(recomendacoes);
        await db.SaveChangesAsync();

        var mensal = (await ObterAsync(tecnico, clienteId, mes))!;
        var enviar = email.Configurado && mensal.EmailDoCliente is not null;
        if (enviar)
        {
            try
            {
                await email.EnviarAsync(Mensagens.RelatorioMensal(mensal, configuracao["Empresa:Nome"]!));
            }
            catch (Exception erro) when (erro is not OperationCanceledException)
            {
                throw new RegraDeNegocioException("O e-mail não saiu. O texto ficou salvo. Confira o servidor de e-mail e tente de novo.");
            }
        }

        relatorio.Liberar(relogio.GetUtcNow().UtcDateTime);
        await db.SaveChangesAsync();
        return enviar;
    }

    private async Task<RelatorioMensal> ObterOuCriarAsync(int clienteId, DateOnly mes)
    {
        var primeiroDia = new DateOnly(mes.Year, mes.Month, 1);
        if (await db.RelatoriosMensais.FirstOrDefaultAsync(r => r.ClienteId == clienteId && r.Mes == primeiroDia) is { } existente)
            return existente;
        if (!await db.Clientes.AnyAsync(c => c.Id == clienteId))
            throw new RegraDeNegocioException("Escolha um cliente.");

        var novo = new RelatorioMensal(clienteId, primeiroDia);
        db.RelatoriosMensais.Add(novo);
        return novo;
    }
}
