using AutoMapper;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using System.ComponentModel.DataAnnotations;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;

public static class ReviewRoutes
{
    public static void MapReviews(this WebApplication app, byte[] tokenKey)
    {
        app.MapPost("/api/auth/register", async (RegisterInput input, HttpContext context, ReviewDb db) =>
        {
            if (Check(input, context) is { } error) return error;
            var username = input.Username!.Trim();
            if (await db.Users.AnyAsync(x => x.Username == username))
                return Results.Conflict(new { error = Message("taken", context) });
            var user = new ReviewUser { Username = username };
            user.PasswordHash = new PasswordHasher<ReviewUser>().HashPassword(user, input.Password!);
            db.Users.Add(user);
            await db.SaveChangesAsync();
            return Results.Ok(new { user.Id, user.Username });
        });

        app.MapPost("/api/auth/login", async (LoginInput input, HttpContext context, ReviewDb db) =>
        {
            if (Check(input, context) is { } error) return error;
            var user = await db.Users.FirstOrDefaultAsync(x => x.Username == input.Username);
            if (user is null || new PasswordHasher<ReviewUser>().VerifyHashedPassword(user, user.PasswordHash, input.Password!) == PasswordVerificationResult.Failed)
                return Results.Unauthorized();
            var token = new JwtSecurityToken(
                claims: [new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()), new Claim(ClaimTypes.Name, user.Username)],
                expires: DateTime.UtcNow.AddHours(8),
                signingCredentials: new SigningCredentials(new SymmetricSecurityKey(tokenKey), SecurityAlgorithms.HmacSha256));
            return Results.Ok(new { token = new JwtSecurityTokenHandler().WriteToken(token) });
        });

        app.MapGet("/api/products", async (ReviewDb db) =>
            await db.Products.AsNoTracking().Select(product => new
            {
                product.Id,
                product.Name,
                Rating = db.Reviews.Where(x => x.ProductId == product.Id).Average(x => (double?)x.Rating) ?? 0,
                ReviewCount = db.Reviews.Count(x => x.ProductId == product.Id)
            }).ToListAsync());

        app.MapPost("/api/products", async (ProductInput input, HttpContext context, ReviewDb db) =>
        {
            if (Check(input, context) is { } error) return error;
            var product = new Product { Name = input.Name!.Trim() };
            db.Products.Add(product);
            await db.SaveChangesAsync();
            return Results.Created($"/api/products/{product.Id}", product);
        }).RequireAuthorization();

        app.MapGet("/api/products/{id:guid}/reviews", async (Guid id, ReviewDb db, IMapper mapper) =>
        {
            if (!await db.Products.AnyAsync(x => x.Id == id)) return Results.NotFound();
            var reviews = await db.Reviews.Include(x => x.User).AsNoTracking()
                .Where(x => x.ProductId == id).OrderByDescending(x => x.CreatedAt).ToListAsync();
            return Results.Ok(mapper.Map<List<ReviewDto>>(reviews));
        });

        app.MapPost("/api/products/{id:guid}/reviews", async (Guid id, ReviewInput input, HttpContext context, ReviewDb db, IMapper mapper) =>
        {
            if (Check(input, context) is { } error) return error;
            if (!await db.Products.AnyAsync(x => x.Id == id)) return Results.NotFound();
            var review = mapper.Map<ProductReview>(input);
            review.ProductId = id;
            review.UserId = UserId(context);
            db.Reviews.Add(review);
            await db.SaveChangesAsync();
            review.User = (await db.Users.FindAsync(review.UserId))!;
            return Results.Created($"/api/reviews/{review.Id}", mapper.Map<ReviewDto>(review));
        }).RequireAuthorization();

        app.MapPut("/api/reviews/{id:guid}", async (Guid id, ReviewInput input, HttpContext context, ReviewDb db, IMapper mapper) =>
        {
            if (Check(input, context) is { } error) return error;
            var review = await db.Reviews.Include(x => x.User).FirstOrDefaultAsync(x => x.Id == id);
            if (review is null) return Results.NotFound();
            if (review.UserId != UserId(context)) return Results.Forbid();
            mapper.Map(input, review);
            await db.SaveChangesAsync();
            return Results.Ok(mapper.Map<ReviewDto>(review));
        }).RequireAuthorization();

        app.MapDelete("/api/reviews/{id:guid}", async (Guid id, HttpContext context, ReviewDb db) =>
        {
            var review = await db.Reviews.FindAsync(id);
            if (review is null) return Results.NotFound();
            if (review.UserId != UserId(context)) return Results.Forbid();
            db.Reviews.Remove(review);
            await db.SaveChangesAsync();
            return Results.NoContent();
        }).RequireAuthorization();
    }

    private static Guid UserId(HttpContext context) =>
        Guid.Parse(context.User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    private static IResult? Check<T>(T input, HttpContext context)
    {
        var errors = new List<ValidationResult>();
        if (System.ComponentModel.DataAnnotations.Validator.TryValidateObject(input!, new ValidationContext(input!), errors, true)) return null;
        return Results.ValidationProblem(errors.GroupBy(x => x.MemberNames.FirstOrDefault() ?? "input")
            .ToDictionary(x => x.Key, x => x.Select(error => Message(error.ErrorMessage ?? "invalid", context)).ToArray()));
    }

    private static string Message(string key, HttpContext context)
    {
        var spanish = context.Request.Headers.AcceptLanguage.ToString().StartsWith("es", StringComparison.OrdinalIgnoreCase);
        return (key, spanish) switch
        {
            ("required", true) => "Este campo es obligatorio.",
            ("length", true) => "El texto es demasiado largo.",
            ("password", true) => "La clave debe tener al menos 6 caracteres.",
            ("rating", true) => "La calificacion debe estar entre 1 y 5.",
            ("taken", true) => "El nombre ya existe.",
            ("required", false) => "This field is required.",
            ("length", false) => "The text is too long.",
            ("password", false) => "The password needs at least 6 characters.",
            ("rating", false) => "Rating must be between 1 and 5.",
            ("taken", false) => "Username already exists.",
            _ => spanish ? "Valor invalido." : "Invalid value."
        };
    }
}

public class ReviewDb(DbContextOptions<ReviewDb> options) : DbContext(options)
{
    public DbSet<ReviewUser> Users => Set<ReviewUser>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<ProductReview> Reviews => Set<ProductReview>();
    protected override void OnModelCreating(ModelBuilder model) =>
        model.Entity<ReviewUser>().HasIndex(x => x.Username).IsUnique();
}

public class ReviewUser
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Username { get; set; } = "";
    public string PasswordHash { get; set; } = "";
}

public class Product
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
}

public class ProductReview
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ProductId { get; set; }
    public Guid UserId { get; set; }
    public ReviewUser User { get; set; } = null!;
    public int Rating { get; set; }
    public string Text { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class ReviewDto
{
    public Guid Id { get; set; }
    public string Username { get; set; } = "";
    public int Rating { get; set; }
    public string Text { get; set; } = "";
    public DateTime CreatedAt { get; set; }
}

public class RegisterInput
{
    [Required(ErrorMessage = "required")]
    public string? Username { get; set; }
    [Required(ErrorMessage = "required")]
    [MinLength(6, ErrorMessage = "password")]
    public string? Password { get; set; }
}

public class LoginInput
{
    [Required(ErrorMessage = "required")]
    public string? Username { get; set; }
    [Required(ErrorMessage = "required")]
    public string? Password { get; set; }
}

public class ProductInput
{
    [Required(ErrorMessage = "required")]
    public string? Name { get; set; }
}

public class ReviewInput
{
    [RatingRange]
    public int Rating { get; set; }
    [Required(ErrorMessage = "required")]
    [StringLength(500, ErrorMessage = "length")]
    public string? Text { get; set; }
}

public class RatingRangeAttribute : ValidationAttribute
{
    public override bool IsValid(object? value) => value is int number && number is >= 1 and <= 5;
    public override string FormatErrorMessage(string name) => "rating";
}
