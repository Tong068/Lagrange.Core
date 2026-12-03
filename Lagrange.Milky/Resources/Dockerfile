FROM mcr.microsoft.com/dotnet/sdk:10.0.404-noble AS build
ARG SOURCE_REVISION=local-build
WORKDIR /src
ENV DOTNET_PROCESSOR_COUNT=2
COPY Lagrange.Milky/*.csproj Lagrange.Milky/
COPY Lagrange.Core/*.csproj Lagrange.Core/
COPY Lagrange.Core.Generator/*.csproj Lagrange.Core.Generator/
COPY Lagrange.Proto.Generator/*.csproj Lagrange.Proto.Generator/
COPY Lagrange.Proto/*.csproj Lagrange.Proto/
COPY Lagrange.Milky.Generator/*.csproj Lagrange.Milky.Generator/
RUN dotnet restore Lagrange.Milky/Lagrange.Milky.csproj -p:PublishAot=false -p:IsAotCompatible=false
COPY Lagrange.Core/ Lagrange.Core/
COPY Lagrange.Core.Generator/ Lagrange.Core.Generator/
COPY Lagrange.Proto/ Lagrange.Proto/
COPY Lagrange.Proto.Generator/ Lagrange.Proto.Generator/
COPY Lagrange.Milky/ Lagrange.Milky/
COPY Lagrange.Milky.Generator/ Lagrange.Milky.Generator/
RUN dotnet publish Lagrange.Milky/Lagrange.Milky.csproj -c Release --no-restore \
    -m:2 -p:UseSharedCompilation=false \
    -p:PublishAot=false -p:IsAotCompatible=false -p:UseAppHost=false \
    -p:SourceRevisionId=$SOURCE_REVISION --self-contained false -o /out

FROM mcr.microsoft.com/dotnet/runtime:10.0.9-noble
RUN mkdir -p /data /opt/lagrange \
    && chown 1654:1654 /data \
    && chmod 0700 /data
COPY --from=build /out/ /opt/lagrange/
COPY deploy/appsettings.docker.json /opt/lagrange/appsettings.default.json
COPY deploy/docker-entrypoint.sh /usr/local/bin/lagrange-milky
RUN chmod 755 /usr/local/bin/lagrange-milky
ENV DOTNET_EnableDiagnostics=0 \
    DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
WORKDIR /data
USER 1654:1654
EXPOSE 3000
STOPSIGNAL SIGTERM
ENTRYPOINT ["/usr/local/bin/lagrange-milky"]
