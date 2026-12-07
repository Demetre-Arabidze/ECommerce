using ECommerce.Application.Contracts.Queries;
using ECommerce.Application.Contracts.Repositories;
using ECommerce.Application.Contracts.Services;
using ECommerce.Application.Mappings;
using ECommerce.Application.Services;
using ECommerce.Infrastructure.Configuration;
using ECommerce.Infrastructure.Checkout;
using ECommerce.Infrastructure.Data;
using ECommerce.Infrastructure.Data.Seeder;
using ECommerce.Infrastructure.Email;
using ECommerce.Infrastructure.Email.Outbox;
using ECommerce.Infrastructure.Identity;
using ECommerce.Infrastructure.Queries;
using ECommerce.Infrastructure.Repositories;
using ECommerce_API;
using ECommerce_API.Authentication;
using ECommerce_API.Middlewares;
using Mapster;
using MapsterMapper;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.Net.Http.Headers;
using Microsoft.OpenApi;
using System.ComponentModel.DataAnnotations;
using System.Security.Claims;

if (args.Contains(DemoCatalogCommand.Name, StringComparer.OrdinalIgnoreCase))
{
    Environment.ExitCode = await DemoCatalogCommand.RunAsync(args);
    return;
}

var builder = WebApplication.CreateBuilder(args);
var authenticationSecurity = builder.Configuration.GetSection(AuthenticationSecurityOptions.SectionName)
    .Get<AuthenticationSecurityOptions>() ?? new AuthenticationSecurityOptions();
Validator.ValidateObject(authenticationSecurity, new ValidationContext(authenticationSecurity), validateAllProperties: true);

// Database
builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlServer(
        builder.Configuration.GetConnectionString("DefaultConnection")));

// Identity
builder.Services
    .AddIdentity<ApplicationUser, ApplicationRole>(options =>
    {
        options.Password.RequiredLength = 8;
        options.Password.RequireDigit = true;
        options.Password.RequireUppercase = true;
        options.Password.RequireLowercase = true;
        options.Password.RequireNonAlphanumeric = false;

        options.User.RequireUniqueEmail = true;
        options.Lockout.AllowedForNewUsers = true;
        options.Lockout.MaxFailedAccessAttempts = authenticationSecurity.FailedAttempts;
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(authenticationSecurity.LockoutMinutes);
    })
    .AddUserStore<NexoraUserStore>()
    .AddEntityFrameworkStores<ApplicationDbContext>()
    .AddDefaultTokenProviders();

// JWT Settings
var jwtSettings = builder.Configuration
    .GetSection("JwtSettings")
    .Get<JwtSettings>()
    ?? throw new InvalidOperationException(
        "JWT settings are missing from configuration.");

if (string.IsNullOrWhiteSpace(jwtSettings.Secret) ||
    string.IsNullOrWhiteSpace(jwtSettings.Issuer) ||
    string.IsNullOrWhiteSpace(jwtSettings.Audience) ||
    jwtSettings.AccessTokenExpiryMinutes <= 0)
{
    throw new InvalidOperationException(
        "JWT settings contain missing or invalid values.");
}

// Decode the Base64 secret into its original 32 random bytes.
var key = Convert.FromBase64String(jwtSettings.Secret);

if (key.Length < 32)
{
    throw new InvalidOperationException(
        "JWT secret must contain at least 32 bytes.");
}

// Register JWT settings for dependency injection.
builder.Services.Configure<JwtSettings>(
    builder.Configuration.GetSection("JwtSettings"));

builder.Services.AddScoped<IJwtTokenService, JwtTokenService>();
builder.Services.AddSingleton<AccountSecurityVersion>();
builder.Services.AddScoped<JwtAccountValidator>();
builder.Services.AddScoped<JwtAccountEvents>();
builder.Services.AddAuthenticationRateLimits(authenticationSecurity);

builder.Services.AddScoped<IAuthService, AuthService>();

builder.Services.AddScoped<IUserService, UserService>();

builder.Services.AddOptions<EmailSettings>()
    .BindConfiguration(EmailSettings.SectionName)
    .ValidateDataAnnotations()
    .ValidateOnStart();
builder.Services.AddScoped<IEmailService, SmtpEmailService>();
builder.Services.AddOptions<EmailTemplateSettings>()
    .BindConfiguration(EmailTemplateSettings.SectionName)
    .ValidateDataAnnotations()
    .ValidateOnStart();
builder.Services.AddSingleton<IEmailTemplateRenderer, NexoraEmailTemplateRenderer>();
builder.Services.AddEmailOutbox();
builder.Services.AddOrderEmailNotifications();
builder.Services.AddStaffNotifications();
builder.Services.AddPasswordChangeNotifications();

builder.Services.AddScoped(typeof(IGenericRepository<>), typeof(GenericRepository<>));

builder.Services.AddScoped<IUnitOfWork, UnitOfWork>();

builder.Services.AddScoped<ICategoryRepository, CategoryRepository>();

builder.Services.AddScoped<ICategoryService, CategoryService>();

builder.Services.AddScoped<IProductRepository, ProductRepository>();

builder.Services.AddScoped<IProductService, ProductService>();

builder.Services.AddScoped<IInventoryRepository, InventoryRepository>();

builder.Services.AddScoped<IInventoryService, InventoryService>();

builder.Services.AddScoped<ICartRepository, CartRepository>();

builder.Services.AddScoped<ICartService, CartService>();

builder.Services.AddScoped<IWishlistRepository, WishlistRepository>();

builder.Services.AddScoped<IWishlistService, WishlistService>();

builder.Services.AddScoped<IAddressRepository, AddressRepository>();

builder.Services.AddScoped<IAddressService, AddressService>();

builder.Services.AddScoped<IOrderRepository, OrderRepository>();

builder.Services.AddScoped<IOrderService, OrderService>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<ICheckoutConfirmation, CheckoutConfirmation>();

builder.Services.AddScoped<IProductReviewRepository,ProductReviewRepository>();

builder.Services.AddScoped<IProductReviewService,ProductReviewService>();

builder.Services.AddScoped<IDiscountRepository,DiscountRepository>();

builder.Services.AddScoped<IDiscountService,DiscountService>();

builder.Services.AddScoped<IPricingService,PricingService>();

builder.Services.AddScoped<IAdminDashboardQuery,AdminDashboardQuery>();

// JWT Authentication
builder.Services
    .AddAuthentication(options =>
    {
        options.DefaultAuthenticateScheme =
            JwtBearerDefaults.AuthenticationScheme;

        options.DefaultChallengeScheme =
            JwtBearerDefaults.AuthenticationScheme;

        options.DefaultScheme =
            JwtBearerDefaults.AuthenticationScheme;
    })
    .AddJwtBearer(options =>
    {
        options.EventsType = typeof(JwtAccountEvents);
        options.IncludeErrorDetails = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwtSettings.Issuer,

            ValidateAudience = true,
            ValidAudience = jwtSettings.Audience,

            ValidateLifetime = true,
            RequireExpirationTime = true,

            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(key),

            RoleClaimType = ClaimTypes.Role,

            ClockSkew = TimeSpan.FromMinutes(1)
        };
    });

builder.Services.AddAuthorization();

// Controllers
builder.Services.AddControllers();

builder.Services.AddOpenApi();

builder.Services.AddSwaggerGen(options =>
{
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        Description = "Enter your JWT token"
    });

    options.AddSecurityRequirement(document =>
        new OpenApiSecurityRequirement
        {
            [new OpenApiSecuritySchemeReference("Bearer", document)] = []
        });
});

var config = new TypeAdapterConfig();

config.Scan(typeof(MappingConfig).Assembly);

builder.Services.AddSingleton(config);
builder.Services.AddScoped<IMapper, ServiceMapper>();

builder.Services.AddCors(options =>
{
    options.AddPolicy("AngularClient", policy =>
    {
        policy
            .WithOrigins("http://localhost:4200")
            .AllowAnyHeader()
            .AllowAnyMethod()
            .WithExposedHeaders(HeaderNames.RetryAfter);
    });
});

var app = builder.Build();

// Seed roles first
await RoleSeeder.SeedRolesAsync(app.Services);

// Seed Admin only in Development
if (app.Environment.IsDevelopment())
{
    await AdminSeeder.SeedAdminAsync(app.Services);
}

app.UseMiddleware<ErrorHandlingMiddleware>();

// HTTP Request Pipeline
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.UseSwagger();
    app.UseSwaggerUI();

}

app.UseHttpsRedirection();

app.UseRouting();

app.UseCors("AngularClient");

app.UseRateLimiter();

app.UseAuthentication();

app.UseAuthorization();

app.MapControllers();

app.Run();

public partial class Program { }
