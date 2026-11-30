using AutoMapper;
using FluentValidation;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using p48_lessons_asp.Data;
using p48_lessons_asp.Data.Entity;
using p48_lessons_asp.DTO.Product;
using p48_lessons_asp.Models;
using p48_lessons_asp.Models.ProductRequestModels;
using p48_lessons_asp.Services.FluentValidation;
using p48_lessons_asp.Services.Slug;
using p48_lessons_asp.Services.StorageService;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace p48_lessons_asp.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class ProductsController : ControllerBase
    {
        private readonly DataContext _dataContext;
        private readonly IValidator<CreateProductModel> _validator;
        private readonly IValidator<CreateProductImageRequest> _imageValidator;
        private readonly ISlugService _slugService;
        private readonly IStorageService _storageService;
        private readonly IMapper _mapper;
        private readonly ILogger<ProductsController> _logger; // Додано логер

        public ProductsController(
            DataContext dataContext,
            IValidator<CreateProductModel> validator,
            ISlugService slugService,
            IMapper mapper,
            IValidator<CreateProductImageRequest> imageValidator,
            IStorageService storageService,
            ILogger<ProductsController> logger) // Додано логер у конструктор
        {
            _dataContext = dataContext;
            _validator = validator;
            _slugService = slugService;
            _mapper = mapper;
            _imageValidator = imageValidator;
            _storageService = storageService;
            _logger = logger;
        }

        [HttpGet]
        public async Task<IActionResult> GetProducts()
        {
            try
            {
                var products = await _dataContext.Products
                    .Where(p => p.DeletedAt == null)
                    .Include(p => p.ProductImages)
                    .ToListAsync();

                if (products == null || products.Count == 0)
                {
                    return new ObjectResult(
                        new ResponseModel<object>
                        {
                            StatusCode = 404,
                            Message = "Products not found",
                        })
                    {
                        StatusCode = 404
                    };
                }

                var productDtos = _mapper.Map<List<ProductDto>>(products);

                return new ObjectResult(
                    new ResponseModel<List<ProductDto>>
                    {
                        StatusCode = 200,
                        Message = "Ok",
                        Data = productDtos
                    })
                {
                    StatusCode = 200
                };
            }
            catch (OperationCanceledException ex)
            {
                _logger.LogError(ex, "Database error while getting products");
                return new ObjectResult(
                    new ResponseModel<object>
                    {
                        StatusCode = StatusCodes.Status500InternalServerError,
                        Message = "Cannot get products. See server logs",
                    })
                {
                    StatusCode = StatusCodes.Status500InternalServerError
                };
            }
        }

        [HttpPost]
        [Route("product-image")]
        public async Task<IActionResult> CreateProductImage([FromForm] CreateProductImageRequest model)
        {
            var validationResult = _imageValidator.GetErrors(model);
            if (validationResult != null)
            {
                _logger.LogWarning("Validation failed for creating product image. ProductId: {ProductId}", model.ProductId);
                return new ObjectResult(validationResult) { StatusCode = 400 };
            }

            var product = await _dataContext.Products.FirstOrDefaultAsync(p => p.Id == model.ProductId);
            if (product == null)
            {
                _logger.LogWarning("Product with ID {ProductId} not found while adding image", model.ProductId);
                return new ObjectResult(new
                {
                    StatusCode = 404,
                    Message = "Product not found"
                })
                {
                    StatusCode = 404
                };
            }

            var imageUrl = await _storageService.SaveFileAsync(nameof(Product), product.Name, model.Image);
            if (string.IsNullOrEmpty(imageUrl))
            {
                _logger.LogError("Failed to save image file for product {ProductId}", product.Id);
                return new ObjectResult(new
                {
                    StatusCode = 503,
                    Message = "Product image not added"
                })
                {
                    StatusCode = 503
                };
            }

            var productImage = new Data.Entity.ProductImage
            {
                Url = imageUrl,
                ProductId = product.Id,
                Order = 0
            };

            try
            {
                await _dataContext.ProductImages.AddAsync(productImage);
                await _dataContext.SaveChangesAsync();

                _logger.LogInformation("Product image created successfully. ImageId: {ImageId}, ProductId: {ProductId}", productImage.Id, product.Id);

                return new ObjectResult(new
                {
                    StatusCode = 201,
                    Message = "Created",
                    Data = _mapper.Map<ProductImageDto>(productImage)
                })
                {
                    StatusCode = 201
                };
            }
            catch (OperationCanceledException ex)
            {
                _logger.LogError(ex, "Database error while saving product image for product {ProductId}", product.Id);
                return new ObjectResult(new
                {
                    StatusCode = 503,
                    Message = "Service unavailable",
                    Data = (object)null!
                })
                {
                    StatusCode = 503
                };
            }
        }

        [HttpPost]
        public async Task<IActionResult> GetNewProduct([FromBody] CreateProductModel model)
        {
            var validationResult = await _validator.GetErrorsAsync(model);
            if (validationResult != null)
            {
                return new ObjectResult(validationResult) { StatusCode = 400 };
            }

            var product = new Data.Entity.Product()
            {
                Name = model.Name,
                Slug = _slugService.GetSlug(model.Name),
                CategoryId = model.CategoryId,
                Price = model.Price,
                Description = model.Description
            };

            try
            {
                await _dataContext.Products.AddAsync(product);
                await _dataContext.SaveChangesAsync();

                return new ObjectResult(new
                {
                    StatusCode = 201,
                    Message = "Created",
                    Data = _mapper.Map<ProductDto>(product)
                })
                {
                    StatusCode = 201
                };
            }
            catch (OperationCanceledException ex)
            {
                Console.WriteLine($"Created product error: {ex.Message}");
                return new ObjectResult(new
                {
                    StatusCode = 503,
                    Message = "Service is unavailable",
                    Data = (object)null!
                })
                {
                    StatusCode = 503
                };
            }
        }

        [HttpDelete("{id}/hard")]
        public async Task<IActionResult> HardDeleteProduct(Guid id)
        {
            var product = await _dataContext.Products
                .Include(p => p.ProductImages)
                .FirstOrDefaultAsync(p => p.Id == id);

            if (product == null)
            {
                return new ObjectResult(new { StatusCode = 404, Message = "Product not found" })
                { StatusCode = 404 };
            }

            if (product.ProductImages != null)
            {
                foreach (var image in product.ProductImages)
                {
                    await _storageService.DeleteFileAsync(image.Url);
                }
            }

            // Видаляємо з БД
            _dataContext.Products.Remove(product);
            await _dataContext.SaveChangesAsync();

            return new ObjectResult(new { StatusCode = 200, Message = "Product deleted permanently" })
            { StatusCode = 200 };
        }

        [HttpPost]
        [Route("create")]
        public async Task<IActionResult> CreateProduct([FromBody] CreateProductRequest? model)
        {
            return BadRequest();
            // TODO: Validation Logic
            Dictionary<string, string> validationResult = new();
            if (model == null)
            {
                return new ObjectResult(
                    new ResponseModel<object>
                    {
                        StatusCode = StatusCodes.Status400BadRequest,
                        Message = "Product data is required"
                    })
                {
                    StatusCode = StatusCodes.Status400BadRequest
                };
            }
            if (model.Name.Trim().Length == 0)
            {
                validationResult["nameError"] = "Product name is required";
            }

            if (model.Price <= 0)
            {
                validationResult["priceError"] = "Product price must be over zero";
            }
            if (validationResult.Count != 0)
            {
                return new ObjectResult(
                   new ResponseModel<object>
                   {
                       StatusCode = StatusCodes.Status400BadRequest,
                       Message = "Product data is required",
                       Data = validationResult
                   })
                {
                    StatusCode = StatusCodes.Status400BadRequest
                };
            }
            try
            {
                // TODO: Repository Code
                var newProduct = new Data.Entity.Product
                {
                    Name = model.Name,
                    Price = model.Price,
                    Description = model.Description
                };
                _dataContext.Products.Add(newProduct);
                await _dataContext.SaveChangesAsync();
                return new ObjectResult(new ResponseModel<Data.Entity.Product>
                {
                    StatusCode = StatusCodes.Status201Created,
                    Message = "Product successfuly created",
                    Data = newProduct
                });
            }
            catch (OperationCanceledException ex)
            {
                Console.ForegroundColor = ConsoleColor.DarkRed;
                Console.WriteLine($"[CRITICAL] Cannot create new product with reason: {ex.Message} | {DateTime.Now} | ProductsController/CreateProduct");
                Console.ResetColor();

                return new ObjectResult(
                   new ResponseModel<object>
                   {
                       StatusCode = StatusCodes.Status500InternalServerError,
                       Message = "Cannot create product. See server logs",
                   })
                {
                    StatusCode = StatusCodes.Status400BadRequest
                };
            }
        }

        #region Old_example_without_db 
        /*
        private readonly IGenerator<Product> _generator;
        private readonly List<Product> products;
        public ProductsController(IGenerator<Product> generator)
        {
            _generator = generator;
            products = _generator.Generate(100);

        }

        [HttpGet]
        public IActionResult Products([FromQuery] GetProductQueryModel? model)
        {
            System.Console.WriteLine(model);
            return Ok(new
            {
                Status = 200,
                Message = "Ok",
                Products = products
            });
        }
        [HttpGet]
        [Route("query")]
        public IActionResult GetProductsIn([FromQuery] int? startFrom, [FromQuery] int? endsWith)
        {
            if (startFrom.HasValue)
            {
                if (startFrom.Value < 0 || startFrom.Value > products.Count - 1)
                {
                    return BadRequest(new
                    {
                        Status = 400,
                        Message = $"Start from must be in 0-{products.Count}"
                    });
                }
                return Ok(products.Slice(startFrom.Value, (products.Count - 1) - startFrom.Value));
            }
            if (endsWith.HasValue)
            {
                if (endsWith < products.Count || endsWith > products.Count - 1)
                {
                    return BadRequest(new
                    {
                        Status = 400,
                        Message = $"endsWith must be in 0-{products.Count - 1}"
                    });
                }
            }
            return NotFound();
        }

        //Реалізація рут параметру
        [HttpGet("{id}")]
        public IActionResult GetProductById(int id)
        {
            if (id > (products.Count - 1)) return NotFound(new
            {
                Status = 404,
                Message = $"Product with id-{id} not found",
                Data = (object)null!
            });
            // return Ok(products[id]);
            return Ok(new
            {
                Status = 200,
                Message = "Ok",
                Data = products[id]
            });
        }
        // POST: api/products/

        // [FromBody] Only Json body
        // [FromForm] Використовується для форм з html, + надає можливість отримувати файли від користувача
        
        // public IActionResult CreateProducts([FromBody] CreateProductModel? model)
        [HttpPost]
        public async Task<IActionResult> CreateProducts([FromForm] CreateProductModel? model)
        {
            if (model is null)
            {
                // return BadRequest();
                return new ObjectResult(new { message = "Product body is required" }) { StatusCode = StatusCodes.Status400BadRequest };
            }
            if (model.productImage != null)
            {
                var file = model.productImage;
                System.Console.WriteLine("File name: {0}", file.FileName);
                // System.Console.WriteLine("Content: {0}", file.ToString());
                Console.ForegroundColor = ConsoleColor.DarkGreen;
                using(var stream = file.OpenReadStream())
                using(var reader = new StreamReader(stream))
                {
                    string content = reader.ReadToEnd();
                    System.Console.WriteLine(content);
                }
                Console.ResetColor();
            }
            System.Console.WriteLine(model.Product);
            return new ObjectResult(new { status = 201, message = "Created", data = model.Product }) { StatusCode = StatusCodes.Status201Created };
        }

        */
        #endregion
    }
}