import { defineConfig } from "orval";

export const GENERATED_DIR = "app/api/generated";

// 画面から使う API のタグ。別の API を使うときは、ここに足して生成し直す
const TAGS = ["Me", "Employees", "WorkSchedules", "WorkActuals"];

/**
 * OpenAPI 定義のうち、画面の実態に合わないところを生成の前に直す。
 * - ASP.NET Core は数値を文字列でも受け取れるため、数値の型が ["integer", "string"] と出力される。
 *   応答は常に数値で、画面からも数値で送るので、数値だけにする
 * - Accept-Language は必須と出力されるが、ブラウザーが付けるため、関数の引数にしない
 */
function normalize(node) {
  if (Array.isArray(node)) return node.map(normalize);
  if (node === null || typeof node !== "object") return node;
  const result = Object.fromEntries(
    Object.entries(node).map(([key, value]) => [key, normalize(value)])
  );
  const { type, parameters } = result;
  if (
    Array.isArray(type) &&
    type.includes("string") &&
    (type.includes("integer") || type.includes("number"))
  ) {
    const types = type.filter((name) => name !== "string");
    result.type = types.length === 1 ? types[0] : types;
    delete result.pattern;
  }
  if (Array.isArray(parameters)) {
    result.parameters = parameters.filter(
      (parameter) => parameter.name !== "Accept-Language"
    );
  }
  return result;
}

export const createConfig = (directory) => ({
  input: {
    target: "../AspNetCoreSample.WebApi/OpenAPI/swagger.json",
    filters: { tags: TAGS },
    override: { transformer: normalize },
  },
  output: {
    target: `${directory}/endpoints.ts`,
    schemas: `${directory}/model`,
    client: "fetch",
    mode: "split",
    clean: true,
    override: {
      mutator: { path: "app/api/webApiFetch.ts", name: "webApiFetch" },
      // 応答の本文だけを返す。失敗は webApiFetch が例外にする
      fetch: { includeHttpResponseReturnType: false },
    },
  },
});

export default defineConfig({ webapi: createConfig(GENERATED_DIR) });
