using CentralChamados.Web.Dominio;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace CentralChamados.Web.Dados;

public class AppDbContext(DbContextOptions<AppDbContext> options) : IdentityDbContext<Usuario>(options)
{
    public DbSet<Chamado> Chamados => Set<Chamado>();
    public DbSet<Cliente> Clientes => Set<Cliente>();
    public DbSet<Aviso> Avisos => Set<Aviso>();
    public DbSet<RelatorioMensal> RelatoriosMensais => Set<RelatorioMensal>();

    /// <summary>As contas que são da equipe hoje.</summary>
    public IQueryable<Usuario> Tecnicos() =>
        from usuario in Users
        join vinculo in UserRoles on usuario.Id equals vinculo.UserId
        join perfil in Roles on vinculo.RoleId equals perfil.Id
        where perfil.Name == Perfis.Tecnico
        select usuario;

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder); // cria as tabelas do Identity

        builder.Entity<Usuario>(usuario =>
        {
            usuario.Property(u => u.NomeCompleto).HasMaxLength(100);
            usuario.HasOne(u => u.Cliente).WithMany().HasForeignKey(u => u.ClienteId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<Cliente>(cliente =>
        {
            cliente.Property(c => c.Nome).HasMaxLength(120);
            cliente.Property(c => c.Email).HasMaxLength(256);
            cliente.Property(c => c.Telefone).HasMaxLength(30);
            cliente.Property(c => c.Endereco).HasMaxLength(300);
            cliente.Property(c => c.Observacoes).HasMaxLength(2000);
            cliente.HasIndex(c => c.Nome);
        });

        builder.Entity<Chamado>(chamado =>
        {
            chamado.Property(c => c.Titulo).HasMaxLength(120);
            chamado.Property(c => c.Descricao).HasMaxLength(4000);
            chamado.Property(c => c.Solucao).HasMaxLength(4000);

            // Se dois técnicos assumirem ao mesmo tempo, o UPDATE leva "WHERE Status = Aberto":
            // o segundo não altera nenhuma linha e o EF lança DbUpdateConcurrencyException.
            chamado.Property(c => c.Status).IsConcurrencyToken();

            // Restrict: apagar um usuário não pode apagar o histórico de chamados.
            chamado.HasOne(c => c.Cliente).WithMany().HasForeignKey(c => c.ClienteId).OnDelete(DeleteBehavior.Restrict);
            chamado.HasOne(c => c.AbertoPor).WithMany().HasForeignKey(c => c.AbertoPorId).OnDelete(DeleteBehavior.Restrict);
            chamado.HasOne(c => c.Tecnico).WithMany().HasForeignKey(c => c.TecnicoId).OnDelete(DeleteBehavior.Restrict);
            chamado.HasMany(c => c.Comentarios).WithOne().HasForeignKey(c => c.ChamadoId);
            chamado.HasMany(c => c.Historico).WithOne().HasForeignKey(e => e.ChamadoId);
            chamado.HasMany(c => c.Anexos).WithOne().HasForeignKey(a => a.ChamadoId);

            chamado.HasIndex(c => c.Status);
            chamado.HasIndex(c => c.AbertoEm);
            chamado.HasIndex(c => c.EncerradoEm);
        });

        builder.Entity<Comentario>(comentario =>
        {
            comentario.ToTable("Comentarios");
            comentario.Property(c => c.Texto).HasMaxLength(2000);
            comentario.HasOne(c => c.Autor).WithMany().HasForeignKey(c => c.AutorId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<EventoDoChamado>(evento =>
        {
            evento.ToTable("Historico");
            evento.Property(e => e.Acao).HasMaxLength(200);
            evento.Property(e => e.Detalhe).HasMaxLength(4100);
            evento.HasOne(e => e.Autor).WithMany().HasForeignKey(e => e.AutorId).OnDelete(DeleteBehavior.Restrict);
            evento.HasIndex(e => e.CriadoEm);
        });

        builder.Entity<RelatorioMensal>(relatorio =>
        {
            relatorio.Property(r => r.Recomendacoes).HasMaxLength(3000);
            relatorio.HasOne<Cliente>().WithMany().HasForeignKey(r => r.ClienteId); // some junto com o cliente
            relatorio.HasIndex(r => new { r.ClienteId, r.Mes }).IsUnique();
        });

        builder.Entity<Aviso>(aviso =>
        {
            aviso.Property(a => a.Acao).HasMaxLength(200);
            aviso.HasOne(a => a.Chamado).WithMany().HasForeignKey(a => a.ChamadoId); // some junto com o chamado
            aviso.HasOne<Usuario>().WithMany().HasForeignKey(a => a.UsuarioId).OnDelete(DeleteBehavior.Restrict);
            aviso.HasOne(a => a.Autor).WithMany().HasForeignKey(a => a.AutorId).OnDelete(DeleteBehavior.Restrict);
            aviso.HasIndex(a => new { a.UsuarioId, a.Lido });
        });

        builder.Entity<Anexo>(anexo =>
        {
            anexo.ToTable("Anexos");
            anexo.Property(a => a.Nome).HasMaxLength(120);
            anexo.Property(a => a.Tipo).HasMaxLength(50);
            anexo.HasOne(a => a.Autor).WithMany().HasForeignKey(a => a.AutorId).OnDelete(DeleteBehavior.Restrict);
        });
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder builder)
    {
        // O banco não guarda o fuso. Como tudo é gravado em UTC, marcamos isso na leitura.
        builder.Properties<DateTime>().HaveConversion<ConversorUtc>();
    }

    private class ConversorUtc() : ValueConverter<DateTime, DateTime>(
        valor => valor,
        valor => DateTime.SpecifyKind(valor, DateTimeKind.Utc));
}
