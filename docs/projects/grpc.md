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

<!-- related:begin -->
**関連文書**

- [Web API](webapi.md) — Minimal API プロジェクトの構成と起動
- [アーキテクチャ概要](../architecture/index.md) — 全体構成図
- [ビルドと実行](../development/build-run.md) — ツール復元・ビルド・起動
<!-- related:end -->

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
