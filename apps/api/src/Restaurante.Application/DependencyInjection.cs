using FluentValidation;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Restaurante.Application.Comun.Behaviors;
using Restaurante.Application.Features.Categorias;
using Restaurante.Application.Features.GruposModificadores;
using Restaurante.Application.Features.OpcionesModificador;
using Restaurante.Application.Features.Pedidos.RegistrarPedidoWeb;
using Restaurante.Application.Features.Pedidos.Verificacion;
using Restaurante.Application.Features.Platillos;
using Restaurante.Application.Features.Usuarios;
using Restaurante.Application.Features.Variantes;

namespace Restaurante.Application;

public static class DependencyInjection
{
    /// <param name="verificacion">Opciones de la verificación del pedido web (016); sin ellas, modo de pruebas apagado.</param>
    public static IServiceCollection AddApplicationServices(
        this IServiceCollection services, OpcionesVerificacion? verificacion = null,
        Features.WhatsApp.Bot.OpcionesWhatsApp? whatsApp = null)
    {
        var ensamblado = typeof(DependencyInjection).Assembly;

        services.AddMediatR(cfg =>
        {
            cfg.RegisterServicesFromAssembly(ensamblado);
            // El orden de registro es el orden de ejecución: validación primero, luego logging.
            cfg.AddOpenBehavior(typeof(ValidacionBehavior<,>));
            cfg.AddOpenBehavior(typeof(LoggingBehavior<,>));
        });
        services.AddValidatorsFromAssembly(ensamblado);
        // Por petición: guarda las sucursales del restaurante ya leídas.
        services.AddScoped<ResolutorActor>();
        services.AddScoped<ComprobadorUnicidadCategoria>();
        services.AddScoped<ComprobadorUnicidadPlatillo>();
        services.AddScoped<ComprobadorUnicidadVariante>();
        services.AddScoped<ComprobadorUnicidadGrupo>();
        services.AddScoped<ComprobadorUnicidadOpcion>();
        services.AddScoped<ConstructorMenuOfrecido>();
        services.AddScoped<Features.WhatsApp.Bot.MenuWhatsApp>();
        services.AddScoped<Features.WhatsApp.Bot.AtencionWhatsApp>();
        services.AddScoped<Features.WhatsApp.Bot.BotMenuWhatsApp>();
        services.AddScoped<Features.WhatsApp.Bot.ResumenCarritoWhatsApp>();
        services.AddScoped<Features.WhatsApp.Bot.ResumenFinalWhatsApp>();
        services.AddScoped<Features.WhatsApp.Bot.BotCarritoWhatsApp>();
        services.AddScoped<Features.WhatsApp.Bot.BotCierreWhatsApp>();
        services.AddScoped<Features.WhatsApp.Bot.BotOpcionesWhatsApp>();
        services.AddScoped<Features.WhatsApp.Bot.BotEdicionCarritoWhatsApp>();
        services.AddSingleton(whatsApp ?? new Features.WhatsApp.Bot.OpcionesWhatsApp(string.Empty));
        services.AddScoped<ServicioCodigoPedido>();
        services.AddScoped<Features.Impresion.CreadorTrabajosImpresion>();
        services.AddScoped<Features.Pedidos.AvisosPedidoConfirmado>();
        services.AddScoped<Features.Tablero.Acciones.AccionTablero>();
        services.AddSingleton(verificacion ?? new OpcionesVerificacion(ModoPruebas: false));

        return services;
    }
}
