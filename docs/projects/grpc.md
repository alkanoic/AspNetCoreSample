---
related:
  - path: webapi.md
    note: "Minimal API プロジェクトの構成と起動"
  - path: ../architecture/index.md
    note: "全体構成図"
  - path: ../development/build-run.md
    note: "ツール復元・ビルド・起動"
---
# gRPC サービス

`AspNetCoreSample.Grpc` は gRPC サーバーアプリケーションです。

## 起動

```bash
dotnet run --project src/AspNetCoreSample.Grpc
```

## サービス定義

### GreeterService

`Protos/greet.proto` で定義された標準的な Hello World gRPC サービスです。

```protobuf
service Greeter {
  rpc SayHello (HelloRequest) returns (HelloReply);
}

message HelloRequest {
  string name = 1;
}

message HelloReply {
  string message = 1;
}
```

## 機能

- **gRPC Reflection**: 有効（`grpc.reflection` パッケージ使用）
  - クライアントツール（grpcurl 等）からのサービス探索が可能

<!-- related:begin -->
<!-- 自動生成: このブロックは frontmatter の related から tools/doclinks/related.py が生成する。手編集禁止（直すときは frontmatter を編集し python3 tools/doclinks/related.py --write） -->
## 関連文書

*この一覧は、このファイル先頭の frontmatter（`related`）から `tools/doclinks/related.py` が自動生成しています。*

- [Web API](webapi.md) — Minimal API プロジェクトの構成と起動
- [アーキテクチャ概要](../architecture/index.md) — 全体構成図
- [ビルドと実行](../development/build-run.md) — ツール復元・ビルド・起動
<!-- related:end -->
