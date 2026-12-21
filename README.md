# City Weather

Simple ASP.NET Core weather app. It finds a city through Open-Meteo geocoding and displays current weather from Open-Meteo.

Run with:

```sh
dotnet run --project WeatherApp
```

Open the local URL shown in the terminal. The JSON endpoint is `GET /api/weather?city=London`.

The extra product review task runs in the same API. `GET /api/products` returns products with average ratings. Register with `POST /api/auth/register`, then get a JWT from `POST /api/auth/login`. Send it as `Authorization: Bearer <token>` to create products or reviews, and to edit or delete your own reviews. Use `GET /api/products/{id}/reviews` to list reviews, `POST /api/products/{id}/reviews` to add one, and `PUT` or `DELETE /api/reviews/{id}` to change one. Validation errors support `Accept-Language: en` and `Accept-Language: es`. Tokens expire after eight hours and are cleared when the app restarts.
