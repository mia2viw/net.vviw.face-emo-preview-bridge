# 第三者ソフトウェアの確認記録

確認日: 2026-12-08

本拡張は既存インストールの以下のソフトウェアを参照します。第三者のソースコード、DLL、アイコン、アバター素材は本拡張に同梱しません。参照先のライセンスと権利表示は元パッケージに保持し、確認した原文も `Third Party Notices/` に収録しています。

| 対象 | 公式条件 | 実際の利用方法と確認結果 |
| --- | --- | --- |
| FaceEmo 1.7.0 | https://github.com/suzuryg/face-emo/blob/main/LICENSE.md | MIT。既存Editorの一時描画処理のみをHarmonyで補助する。素材や同梱ライブラリは取り込まない。参照・連携可能。原パッケージのライセンス全体を保持する。 |
| NDMF 1.15.0-beta.4 | https://github.com/bdunderscore/ndmf/blob/main/COPYING.md | MIT。既存PreviewSessionからRenderer対応表と表示結果を読み取り、一時コピーへ参照を渡す。NDMF本体は変更せず、プレビュー画像・マテリアルをパッケージへ保存しない。参照・連携可能。 |
| Harmony | https://github.com/pardeike/Harmony/blob/master/LICENSE | MIT。プロジェクトに導入済みの0Harmony.dllを参照し、FaceEmoのEditorメソッドのみをパッチする。独自IDで登録し、ドメインリロード時は自分のパッチだけ解除する。参照・利用可能。 |

各MITライセンスが求める著作権・許諾表示を保持しています。将来DLLや実装を同梱する場合は、その実物のバージョンと全依存物の条件を改めて確認する必要があります。

アバター・テクスチャ・シェーダー等の個別素材の再配布許諾は本拡張が付与するものではありません。本拡張にそれらの素材は含めません。生成したメニューアイコンの配布条件は使用素材の規約に従ってください。

本拡張の自作コードへMIT等の公開ライセンスを指定していません。第三者のMITライセンスは各第三者部分に対するものです。

## VPM配布

[VRChat公式のパッケージ形式](https://vcc.docs.vrchat.com/vpm/packages/)と[リポジトリ形式](https://vcc.docs.vrchat.com/vpm/repos/)を2026-12-08に確認しました。独自パッケージのZIPとmanifestだけをGitHub Releasesへ配置し、既存のVIWTools VPM一覧から参照します。第三者のパッケージを再梱包・再配布せず、依存IDと公式リポジトリの案内のみを記載します。配布ZIPのSHA256はVPM一覧の生成時に付与します。GitHubへの公開は[GitHub利用規約](https://docs.github.com/en/site-policy/github-terms/github-terms-of-service)に従い、自作部分の公開ライセンスは別途選定するまで追加しません。
