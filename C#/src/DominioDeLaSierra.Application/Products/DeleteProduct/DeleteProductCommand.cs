namespace DominioDeLaSierra.Application.Products.DeleteProduct;

public sealed record DeleteProductCommand(Guid Id);

public sealed record DeletedProductDto(Guid Id, string Name);
