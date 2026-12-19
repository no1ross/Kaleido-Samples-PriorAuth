FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
RUN apt-get update && apt-get install -y --no-install-recommends unzip && rm -rf /var/lib/apt/lists/*
WORKDIR /work
COPY . /work
RUN if [ -s compose/certs/local-build-ca.crt ]; then \
      cp compose/certs/local-build-ca.crt /usr/local/share/ca-certificates/local-build-ca.crt && update-ca-certificates; \
    fi
RUN cp compose/NuGet.Local.Config nuget.config && \
    version="$(cat artifacts/kaleido-version.txt)" && \
    dotnet build src/Common/Kaleido.Samples.PriorAuth.Common.csproj -c Debug -p:UseLocalKaleido=false -p:KaleidoVersion="$version" --nologo && \
    dotnet build Kaleido.Samples.PriorAuth.CI.slnf -c Debug -p:UseLocalKaleido=false -p:KaleidoVersion="$version" -m:1 --nologo
RUN mkdir -p /symbols && \
    for package in artifacts/kaleido-packages/*.snupkg; do \
      unzip -j -o "$package" 'lib/net10.0/*.pdb' -d /symbols || exit 1; \
    done
RUN version="$(cat artifacts/kaleido-version.txt)" && \
    for service in CodeSet Configuration History Intake Member Provider Radiology ReferenceData; do \
      dotnet publish "src/Services/$service/Kaleido.Samples.PriorAuth.Direct.$service.csproj" -c Debug -p:UseLocalKaleido=false -p:KaleidoVersion="$version" -o "/publish/$service" --nologo || exit 1; \
      cp /symbols/*.pdb "/publish/$service/" || exit 1; \
    done && \
    dotnet publish src/EventCollector/Kaleido.Samples.PriorAuth.EventCollector.csproj -c Debug -p:UseLocalKaleido=false -p:KaleidoVersion="$version" -o /publish/EventCollector --nologo && \
    cp /symbols/*.pdb /publish/EventCollector/

FROM mcr.microsoft.com/dotnet/aspnet:10.0
RUN apt-get update && apt-get install -y --no-install-recommends ca-certificates curl && rm -rf /var/lib/apt/lists/*
WORKDIR /app
COPY --from=build /publish /app/services
ENTRYPOINT ["dotnet"]
