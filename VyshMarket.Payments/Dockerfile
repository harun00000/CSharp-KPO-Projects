FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY VyshMarket.Payments.csproj ./
RUN dotnet restore VyshMarket.Payments.csproj
COPY *.cs ./
RUN dotnet publish VyshMarket.Payments.csproj --no-restore -c Release -o /app/publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app/publish ./
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "VyshMarket.Payments.dll"]
