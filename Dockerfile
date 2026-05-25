# Backwards-compatible alias for the test runner image.
# Production deploys should use Dockerfile.api; CI tests use Dockerfile.tests
# (also wired into docker-compose.yml). This file builds the same image as
# Dockerfile.tests so older `docker build -f repo/Dockerfile` commands keep working.
FROM mcr.microsoft.com/dotnet/sdk:8.0

ENV DOTNET_NOLOGO=1 \
    DOTNET_CLI_TELEMETRY_OPTOUT=1 \
    DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1 \
    PYTHONDONTWRITEBYTECODE=1 \
    PYTHONUNBUFFERED=1

RUN apt-get update \
    && apt-get install -y --no-install-recommends \
        python3 \
        python3-pip \
        python3-venv \
        curl \
        ca-certificates \
        bc \
    && rm -rf /var/lib/apt/lists/*

WORKDIR /workspace
COPY . /workspace

RUN python3 -m pip install --break-system-packages --no-cache-dir -r repo/requirements.txt \
    && chmod +x repo/run_tests.sh \
    && dotnet restore repo/CartPulse.sln

CMD ["bash", "repo/run_tests.sh"]
