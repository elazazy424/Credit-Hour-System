# syntax=docker/dockerfile:1
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY ["Credit Hours System.Api/CreditHoursSystem.Api.csproj", "Credit Hours System.Api/"]
COPY ["CHS.BLL/CHS.BLL.csproj", "CHS.BLL/"]
COPY ["CHS.DAL/CHS.DAL.csproj", "CHS.DAL/"]
RUN dotnet restore "Credit Hours System.Api/CreditHoursSystem.Api.csproj"
COPY CHS.DAL/ CHS.DAL/
COPY CHS.BLL/ CHS.BLL/
COPY ["Credit Hours System.Api/", "Credit Hours System.Api/"]
RUN dotnet publish "Credit Hours System.Api/CreditHoursSystem.Api.csproj" -c Release -o /app --no-restore /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS runtime
WORKDIR /app
COPY --from=build /app .
# Behind a reverse proxy / ingress that terminates TLS.
ENV ASPNETCORE_HTTP_PORTS=8080 \
    Https__Redirect=false \
    ForwardedHeaders__Enabled=true
EXPOSE 8080
# The .NET images provide a non-root "app" user.
USER app
# Probes: GET /health/live (process up) and /health/ready (database reachable).
ENTRYPOINT ["dotnet", "CreditHoursSystem.Api.dll"]
