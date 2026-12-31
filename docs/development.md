# ScreenInk 開発・リリース手順

## 開発ブランチと main の保護

- `main` から開発ブランチを作成し、変更は開発ブランチにコミットする。
- GitHub Actions の `Package ScreenInk for Windows` は全ブランチへの push と、main を対象にしたプルリクエストで実行される。両方のイベントが発生すると実行が重複することがある。
- main への変更はプルリクエストを経由し、GitHub Actions の `package` チェックの成功を確認してからマージする。
- 個人開発のため他者のレビュー承認は必須にしない。ただし、実機での確認が必要な変更は確認後にマージする。
- main への強制 push や削除は行わない。管理者もブランチ保護ルールに従う。

## 配布物の更新

アプリを変更して新しいバージョンを配布する際は、バージョンと README を更新し、同じソースから作成された Windows ビルドを確認する。正式配布 ZIP は `dist/` に配置し、不要になった旧 ZIP は削除する。

ZIP には `ScreenInk.exe`、`README.md`、`LICENSE.txt`、`THIRD-PARTY-NOTICES.txt` のみを含める。任意の外部ツールである oxipng・pngquant は再配布しない。

開発用 ZIP は GitHub Actions の `ScreenInk-Windows` アーティファクトから取得できる。
