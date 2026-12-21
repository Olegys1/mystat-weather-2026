using System.Text.Json;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddHttpClient("weather", client => client.Timeout = TimeSpan.FromSeconds(10));
var app = builder.Build();
app.UseDefaultFiles();
app.UseStaticFiles();
app.MapGet("/api/weather", async (string city, IHttpClientFactory factory) =>
{
    if (string.IsNullOrWhiteSpace(city)) return Results.BadRequest(new { error = "Enter a city." });
    try
    {
        var client = factory.CreateClient("weather");
        var placeUrl = "https://geocoding-api.open-meteo.com/v1/search?name=" +
            Uri.EscapeDataString(city.Trim()) + "&count=1&language=en&format=json";
        using var places = await client.GetFromJsonAsync<JsonDocument>(placeUrl);
        if (places is null || !places.RootElement.TryGetProperty("results", out var results) || results.GetArrayLength() == 0)
            return Results.NotFound(new { error = "City not found." });
        var place = results[0];
        var latitude = place.GetProperty("latitude").GetDouble();
        var longitude = place.GetProperty("longitude").GetDouble();
        var weatherUrl = $"https://api.open-meteo.com/v1/forecast?latitude={latitude.ToString(System.Globalization.CultureInfo.InvariantCulture)}&longitude={longitude.ToString(System.Globalization.CultureInfo.InvariantCulture)}&current=temperature_2m,relative_humidity_2m,wind_speed_10m,weather_code";
        using var forecast = await client.GetFromJsonAsync<JsonDocument>(weatherUrl);
        if (forecast is null || !forecast.RootElement.TryGetProperty("current", out var current))
            return Results.Problem("Weather data is unavailable.", statusCode: 502);
        var code = current.GetProperty("weather_code").GetInt32();
        var condition = code switch
        {
            0 => "Clear sky",
            1 or 2 or 3 => "Cloudy",
            45 or 48 => "Fog",
            51 or 53 or 55 or 56 or 57 => "Drizzle",
            61 or 63 or 65 or 66 or 67 or 80 or 81 or 82 => "Rain",
            71 or 73 or 75 or 77 or 85 or 86 => "Snow",
            95 or 96 or 99 => "Thunderstorm",
            _ => "Other"
        };
        return Results.Ok(new
        {
            city = place.GetProperty("name").GetString(),
            country = place.GetProperty("country").GetString(),
            temperature = current.GetProperty("temperature_2m").GetDouble(),
            humidity = current.GetProperty("relative_humidity_2m").GetInt32(),
            windSpeed = current.GetProperty("wind_speed_10m").GetDouble(),
            condition
        });
    }
    catch (HttpRequestException) { return Results.Problem("Weather service is unavailable.", statusCode: 502); }
    catch (TaskCanceledException) { return Results.Problem("Weather service timed out.", statusCode: 504); }
    catch (JsonException) { return Results.Problem("Weather data is invalid.", statusCode: 502); }
});
app.Run();
