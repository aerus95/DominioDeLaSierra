namespace DominioDeLaSierra.Application.Products.DeleteProduct;

public interface IDeleteProduct
{
    Task<DeletedProductDto> ExecuteAsync(DeleteProductCommand command, CancellationToken cancellationToken = default);
}
