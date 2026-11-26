using DominioDeLaSierra.Application.Products.DeleteProduct;
using DominioDeLaSierra.Domain;
using DominioDeLaSierra.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace DominioDeLaSierra.Infrastructure.Products;

public sealed class DeleteProductService(
    ApplicationDbContext dbContext,
    IConfiguration configuration) : IDeleteProduct
{
    public const string NotFound = "El producto no existe.";
    public const string InOrders = "Este producto aparece en pedidos. No se elimina para conservar el historial comercial. Puedes desactivarlo desde su edición.";
    public const string InOrderComponents = "Este producto aparece como componente de un pedido. No se elimina para conservar el historial. Puedes desactivarlo desde su edición.";
    public const string InPack = "Este producto forma parte de un pack. Quítalo de esa composición o desactívalo desde su edición.";
    public const string StockHistory = "Este producto tiene movimientos de stock distintos del alta inicial. No se elimina para conservar el inventario. Puedes desactivarlo desde su edición.";

    public async Task<DeletedProductDto> ExecuteAsync(DeleteProductCommand command, CancellationToken cancellationToken = default)
    {
        if (command.Id == Guid.Empty)
        {
            throw new ArgumentException("El producto no es válido.");
        }

        var product = await dbContext.Products
            .FirstOrDefaultAsync(item => item.Id == command.Id, cancellationToken);
        if (product is null)
        {
            throw new ArgumentException(NotFound);
        }

        if (await dbContext.OrderItems.AnyAsync(item => item.ProductId == product.Id, cancellationToken))
        {
            throw new InvalidOperationException(InOrders);
        }

        if (await dbContext.OrderItemComponents.AnyAsync(item => item.ComponentProductId == product.Id, cancellationToken))
        {
            throw new InvalidOperationException(InOrderComponents);
        }

        if (await dbContext.ProductComponents.AnyAsync(item => item.ComponentProductId == product.Id, cancellationToken))
        {
            throw new InvalidOperationException(InPack);
        }

        var stocks = await dbContext.Stocks
            .Include(stock => stock.Movements)
            .Where(stock => stock.ProductId == product.Id)
            .ToListAsync(cancellationToken);
        if (stocks.SelectMany(stock => stock.Movements).Any(movement => movement.Type != StockMovementType.InitialStock))
        {
            throw new InvalidOperationException(StockHistory);
        }

        var imageUrl = product.PrimaryImageUrl;
        var deleted = new DeletedProductDto(product.Id, product.Name);
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var ownComponents = await dbContext.ProductComponents
            .Where(item => item.PackProductId == product.Id)
            .ToListAsync(cancellationToken);
        dbContext.ProductComponents.RemoveRange(ownComponents);

        var wine = await dbContext.Wines.FirstOrDefaultAsync(item => item.ProductId == product.Id, cancellationToken);
        if (wine is not null)
        {
            dbContext.Wines.Remove(wine);
        }

        foreach (var stock in stocks)
        {
            dbContext.StockMovements.RemoveRange(stock.Movements);
            dbContext.Stocks.Remove(stock);
        }

        dbContext.Products.Remove(product);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException exception)
        {
            await transaction.RollbackAsync(cancellationToken);
            if (exception is DbUpdateConcurrencyException)
            {
                throw new ArgumentException(NotFound);
            }

            throw new InvalidOperationException("No se ha podido eliminar el producto porque todavía está en uso. Puedes desactivarlo desde su edición.");
        }

        if (ManagedProductImageFiles.TryResolve(ManagedProductImageFiles.ProductsDirectory(configuration), imageUrl) is { } fullPath)
        {
            ManagedProductImageFiles.DeleteIfExists(fullPath);
        }

        return deleted;
    }
}
