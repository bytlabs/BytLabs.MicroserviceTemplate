using BytLabs.MicroserviceTemplate.Application.Products.Dtos;
using HotChocolate.Types;

namespace BytLabs.MicroserviceTemplate.Api.HotChocolate;

// RECIPE: add a computed field to a DTO type registered with AddDtoType<T>().
// A type extension leaves the DtoType<T> registration (and its filter/sort inputs) untouched.
public class ProductDtoTypeExtension : ObjectTypeExtension<ProductDto>
{
    protected override void Configure(IObjectTypeDescriptor<ProductDto> descriptor)
    {
        // DtoType<T> renames the type (ProductDto -> Product), so bind by runtime type, not by name.
        descriptor.ExtendsType<ProductDto>();

        descriptor.Field("variantCount")
            .Type<NonNullType<IntType>>()
            .Resolve(context => context.Parent<ProductDto>().Variants?.Count ?? 0);
    }
}
