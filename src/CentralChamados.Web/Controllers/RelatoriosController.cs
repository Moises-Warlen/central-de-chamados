using CentralChamados.Web.Dominio;
using CentralChamados.Web.Infra;
using CentralChamados.Web.Models;
using CentralChamados.Web.Servicos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CentralChamados.Web.Controllers;

/// <summary>O técnico vê todos os clientes. O cliente vê só a própria empresa, e quem garante isso é o serviço.</summary>
public class RelatoriosController(
    RelatorioService relatorios, RelatorioMensalService mensais, ClienteService clientes, TimeProvider relogio) : Controller
{
    private UsuarioAtual Atual => User.ParaUsuarioAtual();

    /// <summary>Sem datas, mostra o mês atual.</summary>
    public async Task<IActionResult> Index(DateOnly? de, DateOnly? ate, int? clienteId)
    {
        var (inicio, fim) = Periodo(de, ate);
        try
        {
            await PrepararClientesAsync(clienteId);
            return View(await relatorios.GerarAsync(Atual, inicio, fim, clienteId));
        }
        catch (RegraDeNegocioException erro)
        {
            TempData["Erro"] = erro.Message;
            return RedirectToAction(nameof(Index));
        }
    }

    public async Task<IActionResult> Exportar(DateOnly? de, DateOnly? ate, int? clienteId)
    {
        var (inicio, fim) = Periodo(de, ate);
        try
        {
            string?[] cabecalho =
                ["Número", "Título", "Cliente", "Técnico", "Tipo", "Prioridade", "Status", "Aberto em", "Encerrado em", "Minutos"];
            var linhas = (await relatorios.ExportarAsync(Atual, inicio, fim, clienteId)).Select(c => new[]
            {
                c.Id.ToString(), c.Titulo, c.Cliente, c.Tecnico, c.Tipo.Nome(), c.Prioridade.Nome(), c.Status.Nome(),
                c.AbertoEm.NoHorarioLocal(), c.EncerradoEm?.NoHorarioLocal(), c.MinutosTrabalhados?.ToString()
            });
            return File(Csv.Gerar(linhas.Prepend(cabecalho)), "text/csv", $"chamados-{inicio:yyyy-MM-dd}-a-{fim:yyyy-MM-dd}.csv");
        }
        catch (RegraDeNegocioException erro)
        {
            TempData["Erro"] = erro.Message;
            return RedirectToAction(nameof(Index));
        }
    }

    /// <summary>Sem mês, mostra o mês passado, que já terminou.</summary>
    public async Task<IActionResult> Mensal(int? clienteId, DateOnly? mes)
    {
        await PrepararClientesAsync(clienteId);
        var escolhido = mes is { Year: > 2000 and < 9999 } ? mes.Value : relogio.HojeEmBrasilia().AddMonths(-1);
        ViewData["Mes"] = escolhido.ToString("yyyy-MM");

        var relatorio = await mensais.ObterAsync(Atual, clienteId, escolhido);
        return relatorio is null && (clienteId is not null || !Atual.EhTecnico) ? NotFound() : View(relatorio);
    }

    [HttpPost, Authorize(Roles = Perfis.Tecnico)]
    public Task<IActionResult> SalvarMensal(MensalForm form) =>
        AlterarMensalAsync(form, async () =>
        {
            await mensais.SalvarAsync(form.ClienteId, form.Mes, form.Recomendacoes);
            return "Rascunho salvo. O cliente ainda não vê este texto.";
        });

    [HttpPost, Authorize(Roles = Perfis.Tecnico)]
    public Task<IActionResult> LiberarMensal(MensalForm form) =>
        AlterarMensalAsync(form, async () =>
            await mensais.LiberarAsync(Atual, form.ClienteId, form.Mes, form.Recomendacoes)
                ? "Relatório enviado por e-mail e liberado para o cliente."
                : "Relatório liberado. O cliente já consegue ver na conta dele.");

    private async Task<IActionResult> AlterarMensalAsync(MensalForm form, Func<Task<string>> acao)
    {
        if (!ModelState.IsValid)
            TempData["Erro"] = ModelState.Values.SelectMany(v => v.Errors).First().ErrorMessage;
        else
        {
            try
            {
                TempData["Sucesso"] = await acao();
            }
            catch (RegraDeNegocioException erro)
            {
                TempData["Erro"] = erro.Message;
            }
        }
        return RedirectToAction(nameof(Mensal), new { clienteId = form.ClienteId, mes = form.Mes.ToString("yyyy-MM") });
    }

    private async Task PrepararClientesAsync(int? clienteId)
    {
        if (!Atual.EhTecnico)
            return;
        ViewData["ClienteId"] = clienteId;
        ViewData["Clientes"] = new SelectList(await clientes.AtivosAsync(), "Key", "Value", clienteId);
    }

    private (DateOnly De, DateOnly Ate) Periodo(DateOnly? de, DateOnly? ate)
    {
        var hoje = relogio.HojeEmBrasilia();
        var fim = ate ?? hoje;
        return (de ?? new DateOnly(fim.Year, fim.Month, 1), fim);
    }
}
