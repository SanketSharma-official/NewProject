FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
WORKDIR /src

# Copy csproj and restore
COPY ["PersonCrud.Api/PersonCrud.Api.csproj", "PersonCrud.Api/"]
RUN dotnet restore "PersonCrud.Api/PersonCrud.Api.csproj"

# Copy everything and build
COPY . .
WORKDIR "/src/PersonCrud.Api"
RUN dotnet build "PersonCrud.Api.csproj" -c Release -o /app/build

# Publish stage
FROM build AS publish
RUN dotnet publish "PersonCrud.Api.csproj" -c Release -o /app/publish /p:UseAppHost=false

# Final image
FROM mcr.microsoft.com/dotnet/aspnet:9.0 AS final
WORKDIR /app
EXPOSE 8080
COPY --from=publish /app/publish .
ENTRYPOINT ["dotnet", "PersonCrud.Api.dll"]
