using AutoMapper;
using p48_lessons_asp.DTO.Category;
using p48_lessons_asp.DTO.Product;

namespace p48_lessons_asp.DTO;

public class MappingProfile : Profile
{
    public MappingProfile()
    {
        CreateMap<Data.Entity.Category, CategoryDto>()
            .ForMember(dest => dest.ProductCount,
                opt => opt.MapFrom(src => src.Products != null ? src.Products.Count() : 0));

        CreateMap<Data.Entity.Product, ProductDto>()
            .ForMember(dest => dest.Images, opt => opt.MapFrom(src => src.ProductImages.Take(1)));

        CreateMap<Data.Entity.ProductImage, ProductImageDto>();
    }
}