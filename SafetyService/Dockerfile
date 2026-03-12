FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS base
WORKDIR /app
EXPOSE 8088

FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src
COPY ["SafetyService.csproj", "."]
RUN dotnet restore "./SafetyService.csproj"
COPY . .
WORKDIR "/src/."
RUN dotnet build "SafetyService.csproj" -c Release -o /app/build

FROM build AS publish
RUN dotnet publish "SafetyService.csproj" -c Release -o /app/publish /p:UseAppHost=false

FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .
ENV ASPNETCORE_URLS=http://+:8088
ENTRYPOINT ["dotnet", "SafetyService.dll"]
