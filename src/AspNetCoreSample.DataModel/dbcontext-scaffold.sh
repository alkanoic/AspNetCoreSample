#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"

DDL="${DDL:-../../.devcontainer/docker/volumes/postgresql/initdb.d/001_create_tables.sql}"
PGHOST="${PGHOST:-postgresql}"
PGPORT="${PGPORT:-5432}"
PGUSER="${PGUSER:-root}"
PGPASSWORD="${PGPASSWORD:-postgres}"
PGDATABASE="${PGDATABASE:-sample}"
export PGPASSWORD

psqldef --user "${PGUSER}" --host "${PGHOST}" --port "${PGPORT}" "${PGDATABASE}" < "${DDL}"

dotnet ef dbcontext scaffold "Server=${PGHOST};Username=${PGUSER};Password=${PGPASSWORD};Database=${PGDATABASE}" Npgsql.EntityFrameworkCore.PostgreSQL -o Models -f --no-onconfiguring
# dotnet ef dbcontext scaffold "Server=localhost;User=docker;Password=docker;Database=sample" Pomelo.EntityFrameworkCore.MySql -o Models -f --no-onconfiguring
