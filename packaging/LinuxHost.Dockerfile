# Ubuntu 22.04 supplies glibc 2.35, a compatible baseline for Debian 12+.
FROM ubuntu:22.04
ARG DEBIAN_FRONTEND=noninteractive
ARG DOTNET_VERSION
ARG RUST_VERSION
RUN apt-get update && apt-get install -y --no-install-recommends \
    ca-certificates curl git clang build-essential zlib1g-dev libicu70 libssl3 \
    openjdk-21-jre-headless && \
    curl -fsSL https://packages.microsoft.com/config/ubuntu/22.04/packages-microsoft-prod.deb -o /tmp/microsoft.deb && \
    dpkg -i /tmp/microsoft.deb && rm /tmp/microsoft.deb && \
    apt-get update && apt-get install -y --no-install-recommends powershell && \
    rm -rf /var/lib/apt/lists/*
ENV DOTNET_ROOT=/opt/dotnet
ENV PATH=/opt/dotnet:/root/.cargo/bin:$PATH
RUN curl -fsSL https://dot.net/v1/dotnet-install.sh | bash -s -- --version "$DOTNET_VERSION" --install-dir "$DOTNET_ROOT" && \
    curl -fsSL https://sh.rustup.rs | sh -s -- -y --profile minimal --default-toolchain "$RUST_VERSION" && \
    dotnet --list-sdks && cargo --version && java -version && pwsh --version
WORKDIR /src
RUN git config --global --add safe.directory /src
