// 生成済みの API クライアントが、swagger.json から生成した内容と一致するかを確認する。
import { readdir, readFile, rm } from "node:fs/promises";
import { join } from "node:path";
import { generate } from "orval";
import { createConfig, GENERATED_DIR } from "../orval.config.mjs";

// 生成したコードの相対パスが変わらないように、同じ階層に出力して比べる
const CHECK_DIR = "app/api/.generated-check";

async function readAll(directory) {
  const entries = await readdir(directory, {
    recursive: true,
    withFileTypes: true,
  }).catch(() => []);
  const files = entries.filter((entry) => entry.isFile());
  return new Map(
    await Promise.all(
      files.map(async (file) => {
        const path = join(file.parentPath, file.name);
        return [
          path.slice(directory.length + 1),
          await readFile(path, "utf-8"),
        ];
      })
    )
  );
}

let expected;
try {
  await generate(createConfig(CHECK_DIR));
  expected = await readAll(CHECK_DIR);
} finally {
  await rm(CHECK_DIR, { recursive: true, force: true });
}
const actual = await readAll(GENERATED_DIR);
const different = [...new Set([...expected.keys(), ...actual.keys()])].filter(
  (name) => expected.get(name) !== actual.get(name)
);
if (expected.size === 0 || different.length > 0) {
  console.error(
    `${GENERATED_DIR} が swagger.json と一致しません(${different.join(", ")})。pnpm run api:generate を実行してください`
  );
  process.exit(1);
}
console.log(`API クライアントは最新です(${expected.size} ファイル)`);
