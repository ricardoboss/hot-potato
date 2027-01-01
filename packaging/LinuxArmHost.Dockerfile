# Extend the Linux x64 build image with the ARM target toolchains.
ARG BASE_IMAGE=hotpotato-linux-build:local
FROM ${BASE_IMAGE}
ARG DEBIAN_FRONTEND=noninteractive
RUN dpkg --add-architecture arm64 && dpkg --add-architecture armhf && \
    sed -i 's/^deb http/deb [arch=amd64] http/' /etc/apt/sources.list && \
    printf '%s\n' \
      'deb [arch=arm64,armhf] http://ports.ubuntu.com/ubuntu-ports/ jammy main restricted universe' \
      'deb [arch=arm64,armhf] http://ports.ubuntu.com/ubuntu-ports/ jammy-updates main restricted universe' \
      'deb [arch=arm64,armhf] http://ports.ubuntu.com/ubuntu-ports/ jammy-security main restricted universe' \
      > /etc/apt/sources.list.d/hp-arm.list && \
    apt-get update && apt-get install -y --no-install-recommends \
      llvm lld gcc-aarch64-linux-gnu gcc-arm-linux-gnueabihf zlib1g-dev:arm64 zlib1g-dev:armhf && \
    rm -rf /var/lib/apt/lists/* && \
    rustup target add aarch64-unknown-linux-gnu armv7-unknown-linux-gnueabihf
ENV CARGO_TARGET_AARCH64_UNKNOWN_LINUX_GNU_LINKER=aarch64-linux-gnu-gcc
ENV CARGO_TARGET_ARMV7_UNKNOWN_LINUX_GNUEABIHF_LINKER=arm-linux-gnueabihf-gcc
