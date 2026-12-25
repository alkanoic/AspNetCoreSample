#!/usr/bin/env bash
# DDL を流した使い捨ての PostgreSQL から EF モデルを作り直し、コミット済みの Models と一致するかを検査する。
#   ./check-models.sh          検査だけ
#   ./check-models.sh --write  違うファイルを、作り直した内容で書き換える
set -euo pipefail
cd "$(dirname "$0")"

WRITE=false
case "${1:-}" in
  "") ;;
  --write) WRITE=true ;;
  *) echo "使い方: $0 [--write]" >&2; exit 2 ;;
esac

DDL="../../.devcontainer/docker/volumes/postgresql/initdb.d/001_create_tables.sql"
PORT="${CHECK_MODELS_PORT:-54329}"
CONTAINER="check-models-$$"
OUT="$(mktemp -d)"
trap 'docker rm -f "${CONTAINER}" >/dev/null 2>&1 || true; rm -rf "${OUT}"' EXIT

# devcontainer の中からは公開したポートに届かないため、自分のネットワークに入れて localhost で接続する
if docker inspect --type container "$(hostname)" >/dev/null 2>&1; then
  NETWORK=(--network "container:$(hostname)")
else
  NETWORK=(-p "127.0.0.1:${PORT}:${PORT}")
fi
# DB 名から DbContext の名前が決まるため、sample にする
docker run -d --name "${CONTAINER}" "${NETWORK[@]}" -e POSTGRES_PASSWORD=postgres -e POSTGRES_DB=sample \
  postgres:latest -p "${PORT}" >/dev/null

# 初期化中の一時的なサーバーは TCP を受け付けないため、-h を付けて本来のサーバーの起動を待つ
for _ in $(seq 60); do
  docker exec "${CONTAINER}" pg_isready -q -h 127.0.0.1 -p "${PORT}" && break
  sleep 1
done
docker exec -i "${CONTAINER}" psql -q -v ON_ERROR_STOP=1 -h 127.0.0.1 -p "${PORT}" -U postgres sample < "${DDL}"

dotnet ef dbcontext scaffold \
  "Server=127.0.0.1;Port=${PORT};Username=postgres;Password=postgres;Database=sample" \
  Npgsql.EntityFrameworkCore.PostgreSQL -o "${OUT}" -f --no-onconfiguring \
  --namespace AspNetCoreSample.DataModel.Models --context-namespace AspNetCoreSample.DataModel.Models

# 改行コードは生成する環境で変わるため、違いを無視する
if diff -r --unified=1 --strip-trailing-cr Models "${OUT}"; then
  echo "EF モデルは DDL から生成した内容と一致しています"
  exit 0
fi
if [ "${WRITE}" = false ]; then
  echo "EF モデルが DDL から生成した内容と異なります。src/AspNetCoreSample.DataModel/check-models.sh --write で直してください" >&2
  exit 1
fi
for file in Models/*.cs; do
  [ -e "${OUT}/$(basename "${file}")" ] || rm "${file}"
done
for file in "${OUT}"/*.cs; do
  diff -q --strip-trailing-cr "${file}" "Models/$(basename "${file}")" >/dev/null 2>&1 || cp "${file}" Models/
done
echo "EF モデルを DDL から生成した内容に書き換えました"
