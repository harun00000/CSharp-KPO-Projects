FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY VyshMarket.Orders.csproj ./
RUN dotnet restore VyshMarket.Orders.csproj
COPY *.cs ./
RUN dotnet publish VyshMarket.Orders.csproj --no-restore -c Release -o /app/publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app/publish ./
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "VyshMarket.Orders.dll"]
