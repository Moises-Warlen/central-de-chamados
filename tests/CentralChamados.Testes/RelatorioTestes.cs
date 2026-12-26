using System.Text;
using CentralChamados.Web.Dados;
using CentralChamados.Web.Dominio;
using CentralChamados.Web.Infra;
using CentralChamados.Web.Servicos;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace CentralChamados.Testes;

public sealed class RelatorioTestes : IDisposable
{
    private readonly SqliteConnection _conexao = new("DataSource=:memory:");
    private readonly AppDbContext _db;
    private static readonly UsuarioAtual Tecnico = new("tec", EhTecnico: true);
    private static readonly UsuarioAtual Ana = new("ana", EhTecnico: false, ClienteId: 1);

    public RelatorioTestes()
    {
        _conexao.Open();
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_conexao).Options);
        _db.Database.EnsureCreated();
        _db.Clientes.Add(new Cliente("Padaria", DateTime.UtcNow)); // recebe o Id 1
        _db.SaveChanges();
        _db.Users.Add(new Usuario { Id = "ana", UserName = "ana", NomeCompleto = "Ana", ClienteId = 1 });
        _db.Users.Add(new Usuario { Id = "tec", UserName = "tec", NomeCompleto = "Técnico" });
        _db.SaveChanges();
    }

    private static DateTime Utc(int dia, int hora) => new(2026, 3, dia, hora, 0, 0, DateTimeKind.Utc);

    private void Concluido(DateTime aberto, DateTime fechado, int minutos)
    {
        var chamado = new Chamado("t", "d", Prioridade.Media, 1, "ana", aberto);
        chamado.Assumir("tec", aberto);
        chamado.Concluir("tec", "ok", minutos, fechado);
        _db.Chamados.Add(chamado);
        _db.SaveChanges();
    }

    [Fact]
    public async Task Soma_o_periodo_e_agrupa()
    {
        Concluido(Utc(10, 12), Utc(10, 14), 30);
        Concluido(Utc(10, 12), Utc(10, 16), 65);
        Concluido(Utc(10, 12), Utc(20, 12), 500); // fechado fora do período

        var r = await new RelatorioService(_db).GerarAsync(Tecnico, new(2026, 3, 10), new(2026, 3, 11));

        Assert.Equal((3, 2, 95), (r.Abertos, r.Concluidos, r.MinutosTrabalhados));
        Assert.Equal(3, r.HorasAteConcluir!.Value, 3);
        Assert.Equal(new LinhaDoRelatorio("Padaria", 2, 95), Assert.Single(r.PorCliente));
        Assert.Equal(new LinhaDoRelatorio("Técnico", 2, 95), Assert.Single(r.PorTecnico));
        Assert.Equal(new LinhaDoRelatorio("Média", 2, 95), Assert.Single(r.PorPrioridade));
        Assert.Equal(0, (await new RelatorioService(_db).GerarAsync(Tecnico, new(2026, 3, 10), new(2026, 3, 11), clienteId: 99)).Abertos);
    }

    [Fact]
    public async Task Cliente_so_recebe_a_propria_empresa_e_nenhum_ranking_de_pessoas()
    {
        Concluido(Utc(10, 12), Utc(10, 14), 30);
        _db.Clientes.Add(new Cliente("Clínica", DateTime.UtcNow)); // recebe o Id 2
        _db.SaveChanges();
        _db.Chamados.Add(new Chamado("segredo da clínica", "d", Prioridade.Alta, 2, "tec", Utc(10, 12), TipoDeProblema.Rede));
        _db.SaveChanges();
        var (de, ate) = (new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 31));
        var servico = new RelatorioService(_db);

        foreach (int? pedido in new int?[] { null, 1, 2 }) // mesmo pedindo a clínica, vem a padaria
        {
            var r = await servico.GerarAsync(Ana, de, ate, pedido);
            Assert.Equal((1, 1), (r.Abertos, r.Concluidos));
            Assert.Equal("Outro", Assert.Single(r.Rankings.Problemas).Nome);
            Assert.Empty(r.Rankings.Clientes);
            Assert.Empty(r.Rankings.Tecnicos);
            Assert.Empty(r.PorTecnico);
            Assert.Equal("Padaria", Assert.Single(r.PorCliente).Nome);
            Assert.Equal("Padaria", Assert.Single(await servico.ExportarAsync(Ana, de, ate, pedido)).Cliente);
        }

        // Quem saiu da equipe não é técnico nem tem cliente, então não vê nada.
        Assert.Equal(0, (await servico.GerarAsync(new("ex", EhTecnico: false), de, ate)).Abertos);
        Assert.Equal(2, (await servico.GerarAsync(Tecnico, de, ate)).Abertos);
    }

    [Fact]
    public async Task Rankings_vao_do_maior_para_o_menor()
    {
        Concluido(Utc(10, 12), Utc(10, 14), 30);
        foreach (var tipo in new[] { TipoDeProblema.Rede, TipoDeProblema.Rede, TipoDeProblema.Impressora })
            _db.Chamados.Add(new Chamado("t", "d", Prioridade.Media, 1, "ana", Utc(10, 12), tipo));
        _db.SaveChanges();

        var r = await new RelatorioService(_db).MontarRankingsAsync(Tecnico, new(2026, 3, 1), new(2026, 3, 31), quantos: 2);

        Assert.Equal(new Posicao("Padaria", 4), Assert.Single(r.Clientes));
        Assert.Equal(new Posicao("Técnico", 1, "Média de 2h00 até resolver"), Assert.Single(r.Tecnicos));
        Assert.Equal([new Posicao("Internet e rede", 2), new Posicao("Impressora", 1)], r.Problemas);
    }

    [Fact]
    public async Task O_dia_segue_o_horario_de_brasilia()
    {
        Concluido(Utc(11, 2), Utc(11, 2), 10); // 23h do dia 10 em Brasília

        var servico = new RelatorioService(_db);
        Assert.Equal(1, (await servico.GerarAsync(Tecnico, new(2026, 3, 10), new(2026, 3, 10))).Concluidos);
        Assert.Equal(0, (await servico.GerarAsync(Tecnico, new(2026, 3, 11), new(2026, 3, 11))).Concluidos);
    }

    [Fact]
    public async Task Recusa_periodo_invertido_ou_maior_que_um_ano()
    {
        var servico = new RelatorioService(_db);

        await Assert.ThrowsAsync<RegraDeNegocioException>(() => servico.GerarAsync(Tecnico, new(2026, 3, 2), new(2026, 3, 1)));
        await Assert.ThrowsAsync<RegraDeNegocioException>(() => servico.GerarAsync(Tecnico, new(2024, 1, 1), new(2026, 1, 1)));
    }

    [Fact]
    public void Planilha_protege_contra_formula_e_mantem_aspas()
    {
        var texto = Encoding.UTF8.GetString(Csv.Gerar([["=1+1", "diz \"oi\"; tchau", null]]));

        Assert.Equal("\uFEFF\"'=1+1\";\"diz \"\"oi\"\"; tchau\";\"\"\r\n", texto);
    }

    public void Dispose()
    {
        _db.Dispose();
        _conexao.Dispose();
    }
}
