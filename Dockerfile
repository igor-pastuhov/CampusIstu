FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY CampusIstu.csproj .
RUN dotnet restore CampusIstu.csproj
COPY . .
RUN dotnet publish CampusIstu.csproj --no-restore -c Release -o /out /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
RUN mkdir -p /data/keys && chown -R app:app /data
COPY --from=build /out .
ENV ASPNETCORE_HTTP_PORTS=8080 \
    Campus__DataDirectory=/data
EXPOSE 8080
USER app
ENTRYPOINT ["dotnet", "CampusIstu.dll"]
