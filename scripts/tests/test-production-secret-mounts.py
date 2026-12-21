#!/usr/bin/env python3
"""Assert the production API receives only its Data Protection cert and public CA bundle."""

from __future__ import annotations

import json
import subprocess
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parents[2]
DEPLOY_DIR = REPO_ROOT / "deploy"
CERTS_DIR = DEPLOY_DIR / "certs"
SQL_SERVER_CERTS_DIR = CERTS_DIR / "sql" / "server"

command = [
    "docker",
    "compose",
    "--env-file",
    str(DEPLOY_DIR / ".env.example"),
    "-f",
    str(DEPLOY_DIR / "docker-compose.prod.yml"),
    "config",
    "--format",
    "json",
]

try:
    completed = subprocess.run(
        command,
        check=True,
        capture_output=True,
        text=True,
    )
except subprocess.CalledProcessError as error:
    raise SystemExit(
        "ERROR: docker compose config failed while checking API certificate mounts.\n"
        + error.stderr
    ) from error

config = json.loads(completed.stdout)
api_mounts = config["services"]["retailflow-api"].get("volumes", [])

expected_sources = {
    "/certs/dataprotection.pfx": CERTS_DIR / "dataprotection.pfx",
    "/etc/ssl/certs/retailflow-ca-bundle.crt": CERTS_DIR / "sql" / "ca" / "ca-bundle.crt",
}

mounts_by_target = {mount["target"]: mount for mount in api_mounts}

for target, expected_source in expected_sources.items():
    mount = mounts_by_target.get(target)
    if mount is None:
        raise SystemExit(f"ERROR: API is missing required read-only certificate mount: {target}")

    actual_source = Path(mount["source"]).resolve()
    if actual_source != expected_source.resolve():
        raise SystemExit(
            f"ERROR: Unexpected source for API mount {target}: {actual_source}"
        )

    if not mount.get("read_only", False):
        raise SystemExit(f"ERROR: API certificate mount must be read-only: {target}")

for mount in api_mounts:
    source = Path(mount.get("source", "/")).resolve()
    target = mount.get("target", "")

    if source == CERTS_DIR.resolve() or target == "/certs":
        raise SystemExit(
            "ERROR: API must not mount the complete deploy/certs directory."
        )

    try:
        source.relative_to(SQL_SERVER_CERTS_DIR.resolve())
    except ValueError:
        continue
    else:
        raise SystemExit(
            "ERROR: SQL Server certificate/private-key material must never be mounted into the API."
        )

print("PASS: API mounts only its Data Protection certificate and the public CA bundle, both read-only.")
