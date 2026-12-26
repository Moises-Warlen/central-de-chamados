using CentralChamados.Web.Dados;
using CentralChamados.Web.Dominio;
using CentralChamados.Web.Email;
using CentralChamados.Web.Infra;
using CentralChamados.Web.Servicos;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace CentralChamados.Testes;

/// <summary>Serviço com um banco SQLite em memória, criado do zero para cada teste.</summary>
public sealed class ChamadoServiceTestes : IDisposable
{
    private static readonly UsuarioAtual Ana = new("ana", EhTecnico: false, ClienteId: 1);
    private static readonly UsuarioAtual Bruno = new("bruno", EhTecnico: false, ClienteId: 2);
    private static readonly UsuarioAtual Tecnico = new("tecnico", EhTecnico: true);

    private readonly SqliteConnection _conexao = new("DataSource=:memory:");

    public ChamadoServiceTestes()
    {
        _conexao.Open();
        using var db = NovoContexto();
        db.Database.EnsureCreated();
        db.Clientes.Add(new Cliente("Padaria", DateTime.UtcNow)); // recebe o Id 1
        db.SaveChanges();
        db.Clientes.Add(new Cliente("Clínica", DateTime.UtcNow)); // recebe o Id 2
        db.SaveChanges();
        foreach (var usuario in new[] { Ana, Bruno, Tecnico })
            db.Users.Add(new Usuario { Id = usuario.Id, UserName = usuario.Id, NomeCompleto = usuario.Id, ClienteId = usuario.ClienteId });
        db.SaveChanges();
    }

    private AppDbContext NovoContexto() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_conexao).Options);

    private static readonly Demonstracao SemDemonstracao =
        new(new ConfigurationBuilder().Build(), TimeProvider.System);

    private ChamadoService NovoServico() => NovoServico(NovoContexto());

    private static ChamadoService NovoServico(AppDbContext db) =>
        new(db, TimeProvider.System, SemDemonstracao, NovosAvisos(db));

    private static AvisoService NovosAvisos(AppDbContext db)
    {
        var semEmail = new ConfigurationBuilder().Build();
        var enviador = new EnviadorSmtp(semEmail);
        return new AvisoService(db, TimeProvider.System, new FilaDeEmail(enviador, NullLogger<FilaDeEmail>.Instance), enviador, semEmail);
    }

    private Task<int> Abrir(UsuarioAtual usuario, string titulo, Prioridade prioridade = Prioridade.Media) =>
        NovoServico().AbrirAsync(usuario, titulo, "descrição", prioridade);

    [Fact]
    public async Task Cliente_so_ve_os_proprios_chamados()
    {
        await Abrir(Ana, "da Ana");
        var doBruno = await Abrir(Bruno, "do Bruno");

        var lista = await NovoServico().ListarAsync(Ana, new FiltroChamados());

        Assert.Equal("da Ana", Assert.Single(lista.Itens).Titulo);
        Assert.Null(await NovoServico().ObterAsync(doBruno, Ana));
    }

    [Fact]
    public async Task Tecnico_abre_para_o_cliente_que_ligou()
    {
        var id = await NovoServico().AbrirAsync(Tecnico, "por telefone", "x", Prioridade.Media, clienteEscolhido: 1);

        var chamado = await NovoServico().ObterAsync(id, Ana);
        Assert.Equal(("Padaria", "tecnico"), (chamado!.Cliente, chamado.AbertoPor));
        await Assert.ThrowsAsync<RegraDeNegocioException>(() => Abrir(Tecnico, "sem cliente"));
    }

    [Fact]
    public async Task Cliente_nao_consegue_abrir_em_nome_de_outro()
    {
        var id = await NovoServico().AbrirAsync(Ana, "da Ana", "x", Prioridade.Media, clienteEscolhido: 2);

        Assert.NotNull(await NovoServico().ObterAsync(id, Ana));
        Assert.Null(await NovoServico().ObterAsync(id, Bruno));
    }

    [Fact]
    public async Task Cliente_inativo_perde_o_acesso_na_hora()
    {
        var id = await Abrir(Ana, "da Ana");
        await using (var db = NovoContexto())
        {
            (await db.Clientes.FindAsync(1))!.Desativar();
            await db.SaveChangesAsync();
        }

        Assert.Null(await NovoServico().ObterAsync(id, Ana));
        await Assert.ThrowsAsync<RegraDeNegocioException>(() => Abrir(Ana, "outro"));
        Assert.NotNull(await NovoServico().ObterAsync(id, Tecnico));
    }

    [Fact]
    public async Task Cliente_nao_altera_chamado_de_outro_cliente()
    {
        var doBruno = await Abrir(Bruno, "do Bruno");

        Assert.False(await NovoServico().ComentarAsync(doBruno, Ana, "oi"));
        Assert.False(await NovoServico().CancelarAsync(doBruno, Ana));
        Assert.False(await NovoServico().EditarAsync(doBruno, Ana, "x", "x", Prioridade.Baixa));
    }

    [Fact]
    public async Task Tecnico_ve_todos_com_os_mais_urgentes_primeiro()
    {
        await Abrir(Ana, "baixa", Prioridade.Baixa);
        await Abrir(Bruno, "crítica", Prioridade.Critica);

        var lista = await NovoServico().ListarAsync(Tecnico, new FiltroChamados());

        Assert.Equal(["crítica", "baixa"], lista.Itens.Select(c => c.Titulo));
    }

    [Fact]
    public async Task Filtra_por_status_e_por_texto()
    {
        var impressora = await Abrir(Ana, "impressora");
        await Abrir(Ana, "internet");
        await NovoServico().AssumirAsync(impressora, Tecnico);

        var porStatus = await NovoServico().ListarAsync(Ana, new FiltroChamados(StatusChamado.EmAndamento));
        var porTexto = await NovoServico().ListarAsync(Ana, new FiltroChamados(Busca: "inter"));

        Assert.Equal("impressora", Assert.Single(porStatus.Itens).Titulo);
        Assert.Equal("internet", Assert.Single(porTexto.Itens).Titulo);
        Assert.Equal(1, porStatus.TotalPorStatus[StatusChamado.Aberto]);
    }

    [Fact]
    public async Task Divide_em_paginas_e_corrige_pagina_que_nao_existe()
    {
        for (var i = 0; i < ChamadoService.ItensPorPagina + 1; i++)
            await Abrir(Ana, $"chamado {i}");

        var lista = await NovoServico().ListarAsync(Ana, new FiltroChamados(Pagina: 99));

        Assert.Equal(2, lista.Pagina);
        Assert.Equal(2, lista.TotalPaginas);
        Assert.Single(lista.Itens);
    }

    [Fact]
    public async Task Atendimento_completo_fica_gravado()
    {
        var id = await Abrir(Ana, "sem rede");

        await NovoServico().AssumirAsync(id, Tecnico);
        await NovoServico().ComentarAsync(id, Tecnico, "Estou a caminho.");
        await NovoServico().ConcluirAsync(id, Tecnico, "Switch trocado", 30);

        var chamado = await NovoServico().ObterAsync(id, Ana);
        Assert.NotNull(chamado);
        Assert.Equal(StatusChamado.Concluido, chamado.Status);
        Assert.Equal("Switch trocado", chamado.Solucao);
        Assert.Equal("Estou a caminho.", Assert.Single(chamado.Comentarios).Texto);
        Assert.Equal(DateTimeKind.Utc, chamado.AbertoEm.Kind);
    }

    [Fact]
    public async Task Quando_dois_assumem_ao_mesmo_tempo_so_o_primeiro_consegue()
    {
        var id = await Abrir(Ana, "disputado");

        // O segundo técnico leu o chamado ainda aberto...
        await using var contextoAtrasado = NovoContexto();
        await contextoAtrasado.Chamados.SingleAsync(c => c.Id == id);

        // ...e o primeiro assumiu antes dele salvar.
        await NovoServico().AssumirAsync(id, Tecnico);

        var atrasado = NovoServico(contextoAtrasado);
        await Assert.ThrowsAsync<RegraDeNegocioException>(
            () => atrasado.AssumirAsync(id, new UsuarioAtual("bruno", EhTecnico: true)));

        Assert.Equal("tecnico", (await NovoServico().ObterAsync(id, Tecnico))!.TecnicoId);
    }

    [Fact]
    public async Task Filtra_por_prioridade_cliente_tecnico_numero_e_periodo()
    {
        var daAna = await Abrir(Ana, "da Ana", Prioridade.Alta);
        var doBruno = await Abrir(Bruno, "do Bruno", Prioridade.Baixa);
        await NovoServico().AssumirAsync(daAna, Tecnico);
        var hoje = TimeProvider.System.HojeEmBrasilia();

        async Task Confere(FiltroChamados filtro, params int[] esperados) =>
            Assert.Equal(esperados, (await NovoServico().ListarAsync(Tecnico, filtro)).Itens.Select(c => c.Id));

        await Confere(new(Prioridade: Prioridade.Alta), daAna);
        await Confere(new(ClienteId: 2), doBruno);
        await Confere(new(TecnicoId: FiltroChamados.Eu), daAna);
        await Confere(new(TecnicoId: FiltroChamados.Ninguem), doBruno);
        await Confere(new(Busca: $"#{doBruno}"), doBruno);
        await Confere(new(De: hoje, Ate: hoje, Ordem: OrdemDaLista.Antigos), daAna, doBruno);
        await Confere(new(De: hoje.AddDays(1)));
        await Confere(new(Ate: hoje.AddDays(-1)));
    }

    [Fact]
    public async Task Painel_do_cliente_so_conta_os_chamados_dele()
    {
        await Abrir(Ana, "da Ana", Prioridade.Critica);
        var doBruno = await Abrir(Bruno, "do Bruno");
        await NovoServico().AssumirAsync(doBruno, Tecnico);
        await NovoServico().ConcluirAsync(doBruno, Tecnico, "ok", 10);

        var daAna = await NovoServico().MontarPainelAsync(Ana);
        var geral = await NovoServico().MontarPainelAsync(Tecnico);

        Assert.Equal((1, 1, 0), (daAna.NaFila, daAna.UrgentesEmAberto, daAna.ConcluidosEm30Dias));
        Assert.All(daAna.Movimentacoes, m => Assert.Equal("da Ana", m.Titulo));
        Assert.Equal(1, geral.ConcluidosEm30Dias);
        Assert.Equal((14, 2, 1), (geral.Dias.Count, geral.Dias[^1].Abertos, geral.Dias[^1].Concluidos));
    }

    [Fact]
    public async Task Anexo_so_sai_para_quem_ve_o_chamado()
    {
        var id = await Abrir(Ana, "com arquivo");
        await NovoServico().AnexarAsync(id, Ana, "nota.pdf", "%PDF-1.7 teste"u8.ToArray());

        var anexo = Assert.Single((await NovoServico().ObterAsync(id, Tecnico))!.Anexos);

        Assert.Equal("application/pdf", (await NovoServico().BaixarAnexoAsync(id, anexo.Id, Ana))!.Tipo);
        Assert.Null(await NovoServico().BaixarAnexoAsync(id, anexo.Id, Bruno));
        Assert.False(await NovoServico().AnexarAsync(id, Bruno, "nota.pdf", "%PDF-1.7"u8.ToArray()));
    }

    public void Dispose() => _conexao.Dispose();
}
