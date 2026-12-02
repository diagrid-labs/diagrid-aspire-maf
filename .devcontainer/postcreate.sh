set -euo pipefail

curl -fsSL https://downloads.diagrid.io/cli/install.sh | bash
sudo mv ./diagrid /usr/local/bin

# Install exactly the Aspire CLI the demo is built for (Aspire 13 CLIs can't run this AppHost).
curl -fsSL https://aka.ms/aspire/get/install.sh | bash -s -- --version 17.0.0
echo 'export PATH="$HOME/.aspire/bin:$PATH"' >> ~/.bashrc
export PATH="$HOME/.aspire/bin:$PATH"

# Local Dapr mode needs the Dapr runtime, placement and scheduler containers.
dapr uninstall --all || true
dapr init --runtime-version 1.19.2
