#See https://aka.ms/customizecontainer to learn how to customize your debug container and how Visual Studio uses this Dockerfile to build your images for faster debugging.

FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS base
USER app
WORKDIR /app
EXPOSE 8080
EXPOSE 8081

FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src
COPY ["Directory.Build.props", "."]
COPY ["CleanArchitectureWithDDD/CleanArchitectureWithDDD.csproj", "CleanArchitectureWithDDD/"]
COPY ["src/CleanArchitectureWithDDD.Infrastructure/CleanArchitectureWithDDD.Infrastructure.csproj", "src/CleanArchitectureWithDDD.Infrastructure/"]
COPY ["src/CleanArchitectureWithDDD.Application/CleanArchitectureWithDDD.Application.csproj", "src/CleanArchitectureWithDDD.Application/"]
COPY ["src/CleanArchitectureWithDDD.Domain/CleanArchitectureWithDDD.Domain.csproj", "src/CleanArchitectureWithDDD.Domain/"]
COPY ["src/CleanArchitectureWithDDD.Persistence/CleanArchitectureWithDDD.Persistence.csproj", "src/CleanArchitectureWithDDD.Persistence/"]
COPY ["src/CleanArchitectureWithDDD.Presentation/CleanArchitectureWithDDD.Presentation.csproj", "src/CleanArchitectureWithDDD.Presentation/"]
RUN dotnet restore "./CleanArchitectureWithDDD/CleanArchitectureWithDDD.csproj"
COPY . .
WORKDIR "/src/CleanArchitectureWithDDD"
RUN dotnet build "./CleanArchitectureWithDDD.csproj" -c $BUILD_CONFIGURATION -o /app/build

FROM build AS publish
ARG BUILD_CONFIGURATION=Release
RUN dotnet publish "./CleanArchitectureWithDDD.csproj" -c $BUILD_CONFIGURATION -o /app/publish /p:UseAppHost=false

FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .
ENTRYPOINT ["dotnet", "CleanArchitectureWithDDD.dll"]