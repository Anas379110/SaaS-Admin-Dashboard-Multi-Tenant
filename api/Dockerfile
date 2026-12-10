# Build stage
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src
COPY SaaS.Admin.sln .
COPY src/SaaS.Admin.Api/SaaS.Admin.Api.csproj src/SaaS.Admin.Api/
COPY tests/SaaS.Admin.Tests/SaaS.Admin.Tests.csproj tests/SaaS.Admin.Tests/
RUN dotnet restore
COPY . .
RUN dotnet publish src/SaaS.Admin.Api/SaaS.Admin.Api.csproj -c Release -o /app/publish --no-restore

# Runtime stage
FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish .
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "SaaS.Admin.Api.dll"]
