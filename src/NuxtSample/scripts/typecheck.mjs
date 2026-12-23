// vue-tsc で型を検査する。以前から型エラーがあるデモのファイルだけは、結果から除く。
// 新しいファイルは検査の対象になる。除外したファイルの型を直したら、一覧から消す
import { spawnSync } from "node:child_process";

const EXCLUDED = [
  "app/components/NavbarMenu.vue",
  "app/components/PersonArrayControl.vue",
  "app/components/PersonControl.vue",
  "app/pages/index.vue",
  "app/pages/login.vue",
  "app/pages/logined.vue",
  "app/pages/person.vue",
  "app/pages/qrod.vue",
  "app/pages/tabulator.vue",
  "app/plugins/fontawesome.ts",
  "nuxt.config.ts",
];

const { status, stdout, stderr, error } = spawnSync(
  "vue-tsc",
  ["--noEmit", "--pretty", "false"],
  { encoding: "utf-8", maxBuffer: 64 * 1024 * 1024 }
);
if (error) throw error;

// 2 行目以降の字下げされた説明は、直前のエラーに続ける
const errors = stdout.split(/\n(?=\S)/).filter((text) => text.trim());
const remaining = errors.filter(
  (text) => !EXCLUDED.some((file) => text.startsWith(`${file}(`))
);
// エラーを 1 件も読み取れないまま失敗したときは、検査できていない
if (remaining.length > 0 || (status !== 0 && errors.length === 0)) {
  console.error([...remaining, stderr].join("\n").trim());
  process.exit(1);
}
console.log(
  `型エラーはありません(除外したファイルのエラー: ${errors.length} 件)`
);
