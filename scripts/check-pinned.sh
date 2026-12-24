#!/usr/bin/env bash
# Fails when a container image or a GitHub Action is referenced by a tag, which can be moved to other content.
# Images (image: in the compose files, FROM in the Dockerfiles) need @sha256: plus the 64-hex digest; actions (uses: in
# the workflows) need the 40-hex commit SHA. A FROM that names an earlier stage of the same Dockerfile is not an image.
# The images of the Testcontainers fixtures (the literal form XBuilder("image") of MsSql, RabbitMq or Container) and
# of db/Dockerfile must be the same tag@digest as in docker-compose.yml.
# Reads only the files tracked by Git, from the repository root, and lists every reference it rejects.
set -euo pipefail
cd "$(git rev-parse --show-toplevel)"

unpinned=$(
    git ls-files -z -- 'docker-compose*.yml' 'docker-compose*.yaml' |
        xargs -0 -r awk '/^[[:space:]]*image:/ { print FILENAME ":" FNR ": " $0 }' |
        grep -Ev '@sha256:[0-9a-f]{64}([^0-9a-f]|$)' || true

    git ls-files -z -- '*Dockerfile' |
        xargs -0 -r awk '
            FNR == 1 { delete stages }
            toupper($1) == "FROM" {
                i = 2
                if ($i ~ /^--platform=/) i++
                image = tolower($i)
                if (!(image in stages) && image != "scratch") print FILENAME ":" FNR ": " $0
                if (toupper($(i + 1)) == "AS") stages[tolower($(i + 2))] = 1
            }' |
        grep -Ev '@sha256:[0-9a-f]{64}([^0-9a-f]|$)' || true

    git ls-files -z -- '.github/workflows/*.yml' '.github/workflows/*.yaml' |
        xargs -0 -r awk '/^[[:space:]]*(-[[:space:]]*)?uses:/ && !/uses:[[:space:]]*\.\// { print FILENAME ":" FNR ": " $0 }' |
        grep -Ev '@[0-9a-f]{40}([^0-9a-f]|$)' || true

    # Images that must be exactly a compose image: the Testcontainers fixtures (C#, which Dependabot does not read) and
    # db/Dockerfile, which shares its layers with the sqlserver service while Dependabot updates it in a separate PR.
    # git grep exits 1 when nothing matches, which pipefail would turn into a silent failure of the whole script.
    {
        git grep -noE '(MsSql|RabbitMq|Container)Builder\("[^"]+"\)' -- 'tests/*.cs' |
            sed -E 's/^([^:]+:[0-9]+):.*Builder\("([^"]+)"\)$/\1 \2/' || true
        git grep -nE '^FROM[[:space:]]' -- db/Dockerfile |
            sed -E 's/^([^:]+:[0-9]+):FROM[[:space:]]+([^[:space:]]+).*$/\1 \2/' || true
    } |
        while read -r location image; do
            grep -qE "^[[:space:]]*image:[[:space:]]*${image//./\\.}[[:space:]]*$" docker-compose.yml ||
                echo "$location: $image (not the same as in docker-compose.yml)"
        done
)

if [ -n "$unpinned" ]; then
    echo "Not pinned (images need @sha256:<digest>, actions need the commit SHA):"
    echo "$unpinned"
    exit 1
fi

echo "All images and actions are pinned."
