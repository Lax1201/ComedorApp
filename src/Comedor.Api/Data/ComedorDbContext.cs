using System.Text.Json;
using Comedor.Api.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace Comedor.Api.Data;

public sealed class ComedorDbContext : DbContext
{
    public ComedorDbContext(DbContextOptions<ComedorDbContext> options)
        : base(options)
    {
    }

    public DbSet<Categoria> Categorias => Set<Categoria>();

    public DbSet<Producto> Productos => Set<Producto>();

    public DbSet<PlantillaPedido> PlantillasPedido => Set<PlantillaPedido>();

    public DbSet<PlantillaPedidoDetalle> PlantillaPedidoDetalles => Set<PlantillaPedidoDetalle>();

    public DbSet<Comanda> Comandas => Set<Comanda>();

    public DbSet<DetalleComanda> DetalleComandas => Set<DetalleComanda>();

    public DbSet<AdicionComanda> AdicionesComanda => Set<AdicionComanda>();

    public DbSet<TrabajoImpresion> TrabajosImpresion => Set<TrabajoImpresion>();

    public DbSet<ClienteCredito> ClientesCredito => Set<ClienteCredito>();

    public DbSet<AbonoCredito> AbonosCredito => Set<AbonoCredito>();

    public DbSet<GastoMiscelaneo> GastosMiscelaneos => Set<GastoMiscelaneo>();

    public DbSet<ConfiguracionAdministracion> ConfiguracionesAdministracion => Set<ConfiguracionAdministracion>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<TipoPedido>().HaveConversion<string>().HaveMaxLength(20);
        configurationBuilder.Properties<EstadoPago>().HaveConversion<string>().HaveMaxLength(20);
        configurationBuilder.Properties<TipoImpresion>().HaveConversion<string>().HaveMaxLength(30);
        configurationBuilder.Properties<EstadoImpresion>().HaveConversion<string>().HaveMaxLength(30);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Categoria>(entidad =>
        {
            entidad.ToTable("Categorias");
            entidad.HasKey(c => c.Id);
            entidad.Property(c => c.Nombre).IsRequired().HasMaxLength(80);
            entidad.HasIndex(c => c.Orden);
        });

        modelBuilder.Entity<Producto>(entidad =>
        {
            entidad.ToTable("Productos");
            entidad.HasKey(p => p.Id);
            entidad.Property(p => p.Nombre).IsRequired().HasMaxLength(120);
            entidad.Property(p => p.Unidad).IsRequired().HasMaxLength(30);
            entidad.Property(p => p.ImagenArchivo).HasMaxLength(200);
            var comparadorOpciones = new ValueComparer<List<string>>(
                (a, b) => (a ?? new List<string>()).SequenceEqual(b ?? new List<string>()),
                v => v.Aggregate(0, (hash, opcion) => HashCode.Combine(hash, opcion.GetHashCode(StringComparison.Ordinal))),
                v => v.ToList());

            entidad.Property(p => p.OpcionesPreparacion)
                .HasConversion(
                    v => JsonSerializer.Serialize(v, (JsonSerializerOptions?)null),
                    v => string.IsNullOrWhiteSpace(v)
                        ? new List<string>()
                        : JsonSerializer.Deserialize<List<string>>(v, (JsonSerializerOptions?)null) ?? new List<string>())
                .HasColumnName("OpcionesPreparacionJson")
                .HasMaxLength(1000)
                .HasDefaultValueSql("'[]'");

            entidad.Property(p => p.OpcionesPreparacion)
                .Metadata.SetValueComparer(comparadorOpciones);

            entidad.HasOne(p => p.Categoria)
                .WithMany(c => c.Productos)
                .HasForeignKey(p => p.CategoriaId)
                .OnDelete(DeleteBehavior.Restrict);
            entidad.HasIndex(p => new { p.CategoriaId, p.Orden });
            entidad.ToTable(t => t.HasCheckConstraint("CK_Productos_Precio", "PrecioCentavos >= 0"));
        });

        modelBuilder.Entity<PlantillaPedido>(entidad =>
        {
            entidad.ToTable("PlantillasPedido");
            entidad.HasKey(p => p.Id);
            entidad.Property(p => p.Nombre).IsRequired().HasMaxLength(120);
            entidad.HasIndex(p => p.Orden);
        });

        modelBuilder.Entity<PlantillaPedidoDetalle>(entidad =>
        {
            entidad.ToTable("PlantillaPedidoDetalles");
            entidad.HasKey(d => d.Id);
            entidad.HasOne(d => d.Plantilla)
                .WithMany(p => p.Detalles)
                .HasForeignKey(d => d.PlantillaId)
                .OnDelete(DeleteBehavior.Cascade);
            entidad.HasOne(d => d.Producto)
                .WithMany(p => p.PlantillaDetalles)
                .HasForeignKey(d => d.ProductoId)
                .OnDelete(DeleteBehavior.Restrict);
            entidad.ToTable(t => t.HasCheckConstraint("CK_PlantillaDetalles_Cantidad", "Cantidad > 0"));
        });

        modelBuilder.Entity<Comanda>(entidad =>
        {
            entidad.ToTable("Comandas");
            entidad.HasKey(c => c.Id);
            entidad.Property(c => c.FechaOperativa).IsRequired().HasMaxLength(10);
            entidad.Property(c => c.NombreCliente).IsRequired().HasMaxLength(80);
            entidad.Property(c => c.ObservacionesGenerales).HasMaxLength(300);
            entidad.Property(c => c.CantidadPlatos).HasDefaultValue(1);
            entidad.Property(c => c.CargoEmpaqueCentavos).HasDefaultValue(0L);
            entidad.Property(c => c.ClaveIdempotencia).IsRequired().HasMaxLength(100);
            entidad.Property(c => c.HuellaSolicitud).IsRequired().HasMaxLength(64);
            entidad.Property(c => c.FechaCreacion).HasConversion<UtcDateTimeConverter>();
            entidad.Property(c => c.FechaPago).HasConversion<UtcDateTimeConverter>();
            entidad.HasOne(c => c.ClienteCredito)
                .WithMany(cc => cc.Comandas)
                .HasForeignKey(c => c.ClienteCreditoId)
                .OnDelete(DeleteBehavior.Restrict);
            entidad.HasIndex(c => c.ClienteCreditoId);
            entidad.HasIndex(c => new { c.FechaOperativa, c.NumeroDiario }).IsUnique();
            entidad.HasIndex(c => c.ClaveIdempotencia).IsUnique();
            entidad.HasIndex(c => new { c.FechaOperativa, c.FechaCreacion });
            entidad.ToTable(t => t.HasCheckConstraint("CK_Comandas_Numero", "NumeroDiario > 0"));
            entidad.ToTable(t => t.HasCheckConstraint("CK_Comandas_Total", "TotalCentavos >= 0"));
        });

        modelBuilder.Entity<DetalleComanda>(entidad =>
        {
            entidad.ToTable("DetalleComandas");
            entidad.HasKey(d => d.Id);
            entidad.Property(d => d.NumeroRonda).HasDefaultValue(1);
            entidad.Property(d => d.NombreProducto).IsRequired().HasMaxLength(120);
            entidad.Property(d => d.Observaciones).HasMaxLength(200);
            entidad.HasOne(d => d.Comanda)
                .WithMany(c => c.Detalles)
                .HasForeignKey(d => d.ComandaId)
                .OnDelete(DeleteBehavior.Cascade);
            entidad.HasOne(d => d.Producto)
                .WithMany()
                .HasForeignKey(d => d.ProductoId)
                .OnDelete(DeleteBehavior.Restrict);
            entidad.HasIndex(d => d.ComandaId);
            entidad.ToTable(t =>
            {
                t.HasCheckConstraint("CK_DetalleComandas_Cantidad", "Cantidad > 0");
                t.HasCheckConstraint("CK_DetalleComandas_Precio", "PrecioUnitarioCentavos >= 0");
                t.HasCheckConstraint("CK_DetalleComandas_Subtotal", "SubtotalCentavos >= 0");
            });
        });

        modelBuilder.Entity<AdicionComanda>(entidad =>
        {
            entidad.ToTable("AdicionesComanda");
            entidad.HasKey(a => a.Id);
            entidad.Property(a => a.NumeroRonda).HasDefaultValue(1);
            entidad.Property(a => a.ClaveIdempotencia).IsRequired().HasMaxLength(100);
            entidad.Property(a => a.HuellaSolicitud).IsRequired().HasMaxLength(64);
            entidad.Property(a => a.FechaCreacion).HasConversion<UtcDateTimeConverter>();
            entidad.HasIndex(a => a.ClaveIdempotencia).IsUnique();
            entidad.HasIndex(a => new { a.ComandaId, a.NumeroRonda }).IsUnique();
            entidad.HasIndex(a => a.TrabajoImpresionId).IsUnique();
            entidad.HasOne(a => a.Comanda)
                .WithMany(c => c.Adiciones)
                .HasForeignKey(a => a.ComandaId)
                .OnDelete(DeleteBehavior.Cascade);
            entidad.HasOne(a => a.TrabajoImpresion)
                .WithMany()
                .HasForeignKey(a => a.TrabajoImpresionId)
                .OnDelete(DeleteBehavior.Restrict);
            entidad.ToTable(t =>
            {
                t.HasCheckConstraint("CK_AdicionesComanda_Ronda", "NumeroRonda > 0");
                t.HasCheckConstraint("CK_AdicionesComanda_Subtotal", "SubtotalCentavos >= 0");
            });
        });

        modelBuilder.Entity<TrabajoImpresion>(entidad =>
        {
            entidad.ToTable("TrabajosImpresion");
            entidad.HasKey(t => t.Id);
            entidad.Property(t => t.NumeroRonda).HasDefaultValue(1);
            entidad.Property(t => t.FechaCreacion).HasConversion<UtcDateTimeConverter>();
            entidad.Property(t => t.FechaEnvio).HasConversion<UtcDateTimeConverter>();
            entidad.Property(t => t.FechaResultado).HasConversion<UtcDateTimeConverter>();
            entidad.Property(t => t.MensajeError).HasMaxLength(1000);
            entidad.Property(t => t.IdTransporte).HasMaxLength(50);
            entidad.Property(t => t.FechaReporte).HasMaxLength(10);
            entidad.HasOne(t => t.Comanda)
                .WithMany(c => c.TrabajosImpresion)
                .HasForeignKey(t => t.ComandaId)
                .OnDelete(DeleteBehavior.Restrict);
            entidad.HasOne(t => t.ClienteCredito)
                .WithMany()
                .HasForeignKey(t => t.ClienteCreditoId)
                .OnDelete(DeleteBehavior.Restrict);
            entidad.HasIndex(t => new { t.Estado, t.FechaCreacion });
            entidad.HasIndex(t => t.ComandaId);
            entidad.HasIndex(t => t.ClienteCreditoId);
        });

        modelBuilder.Entity<ClienteCredito>(entidad =>
        {
            entidad.ToTable("ClientesCredito");
            entidad.HasKey(c => c.Id);
            entidad.Property(c => c.Nombre).IsRequired().HasMaxLength(80);
            entidad.Property(c => c.Nota).HasMaxLength(150);
            entidad.Property(c => c.Activo).HasDefaultValue(true);
            entidad.Property(c => c.FechaCreacion).HasConversion<UtcDateTimeConverter>();
            entidad.HasIndex(c => c.Nombre).IsUnique();
        });

        modelBuilder.Entity<AbonoCredito>(entidad =>
        {
            entidad.ToTable("AbonosCredito");
            entidad.HasKey(a => a.Id);
            entidad.Property(a => a.Nota).HasMaxLength(200);
            entidad.Property(a => a.FechaCreacion).HasConversion<UtcDateTimeConverter>();
            entidad.Property(a => a.FechaAnulacion).HasConversion<UtcDateTimeConverter>();
            entidad.Property(a => a.FechaOperativa).IsRequired().HasMaxLength(10);
            entidad.Property(a => a.ClaveIdempotencia).IsRequired().HasMaxLength(100);
            entidad.Property(a => a.HuellaSolicitud).IsRequired().HasMaxLength(64);
            entidad.Property(a => a.MotivoAnulacion).HasMaxLength(200);
            entidad.HasIndex(a => a.ClaveIdempotencia).IsUnique();
            entidad.HasIndex(a => new { a.ClienteCreditoId, a.FechaCreacion });
            entidad.HasOne(a => a.ClienteCredito)
                .WithMany(c => c.Abonos)
                .HasForeignKey(a => a.ClienteCreditoId)
                .OnDelete(DeleteBehavior.Restrict);
            entidad.ToTable(t =>
            {
                t.HasCheckConstraint("CK_AbonosCredito_Monto", "MontoCentavos > 0");
            });
        });

        modelBuilder.Entity<GastoMiscelaneo>(entidad =>
        {
            entidad.ToTable("GastosMiscelaneos");
            entidad.HasKey(g => g.Id);
            entidad.Property(g => g.FechaOperativa).IsRequired().HasMaxLength(10);
            entidad.Property(g => g.FechaCreacion).HasConversion<UtcDateTimeConverter>();
            entidad.Property(g => g.Concepto).IsRequired().HasMaxLength(150);
            entidad.Property(g => g.ClaveIdempotencia).IsRequired().HasMaxLength(100);
            entidad.Property(g => g.HuellaSolicitud).IsRequired().HasMaxLength(64);
            entidad.Property(g => g.FechaAnulacion).HasConversion<UtcDateTimeConverter>();
            entidad.Property(g => g.MotivoAnulacion).HasMaxLength(200);
            entidad.HasIndex(g => g.ClaveIdempotencia).IsUnique();
            entidad.HasIndex(g => g.FechaOperativa);
            entidad.ToTable(t =>
            {
                t.HasCheckConstraint("CK_GastosMiscelaneos_Monto", "MontoCentavos > 0");
            });
        });

        modelBuilder.Entity<ConfiguracionAdministracion>(entidad =>
        {
            entidad.ToTable("ConfiguracionAdministracion");
            entidad.HasKey(c => c.Id);
            entidad.Property(c => c.PinHash).IsRequired().HasMaxLength(200);
            entidad.Property(c => c.PinSalt).IsRequired().HasMaxLength(100);
            entidad.Property(c => c.FechaActualizacion).HasConversion<UtcDateTimeConverter>();
        });
    }
}
