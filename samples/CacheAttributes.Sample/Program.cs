using CacheAttributes.Sample;

var builder = WebApplication.CreateBuilder(args);

// Uses Redis when a connection string is configured, otherwise an in-memory cache.
var redis = builder.Configuration.GetConnectionString("Redis");
if (string.IsNullOrWhiteSpace(redis))
    builder.Services.AddCacheAttributes(options => options.DefaultAbsoluteExpiration = TimeSpan.FromMinutes(2));
else
    builder.Services.AddCacheAttributesRedis(
        redisOptions => redisOptions.Configuration = redis,
        options => options.DefaultAbsoluteExpiration = TimeSpan.FromMinutes(2));

builder.Services.AddSingleton<ProductStore>();
builder.Services.AddCachedService<IProductService, ProductService>();

var app = builder.Build();

app.MapGet("/products/{id:int}", async (int id, IProductService products) =>
    await products.GetById(id) is { } product ? Results.Ok(product) : Results.NotFound());

app.MapGet("/products", (string category, int? page, IProductService products) =>
    products.Search(new ProductQuery(category, page ?? 1)));

app.MapGet("/products/count", (IProductService products) => products.Count());

app.MapPut("/products/{id:int}", async (int id, ProductUpdate update, IProductService products) =>
    await products.Update(id, update) ? Results.NoContent() : Results.NotFound());

app.Run();
