# FaceEmo Preview Bridge

FaceEmo 1.7.0 のサムネイル、表情エディターのプレビュー、自動生成するExpressionsメニューアイコンに、NDMFが表示している色・テクスチャ・マテリアルを反映するEditor専用拡張です。

UPM ID: `net.vviw.face-emo-preview-bridge`

## 導入

### ALCOM / VCC（推奨）

リポジトリ追加で次のURLを登録し、アバタープロジェクトのパッケージ管理から **FaceEmo Preview Bridge** を追加してください。

```text
https://mia2viw.github.io/vpm-repos/index.json
```

[配布ページからALCOM / VCCへ追加](https://mia2viw.github.io/vpm-repos/)

依存するFaceEmoとNDMFの公式リポジトリも必要です。

- FaceEmo: https://suzuryg.github.io/vpm-repos/vpm.json
- NDMF: https://vpm.nadena.dev/vpm.json

VPM依存情報は、FaceEmo 1.7.0以降、NDMF 1.10以降、VRChat Avatars SDK 3.10.6以降を指定しています。SDKはこのプロジェクトで確認したバージョンを下限にしています。依存物のバージョン変更は、ALCOM / VCCが示す変更内容を確認して適用してください。本拡張に依存パッケージやDLLは同梱していません。

### Unity Package Managerから導入

VPM依存物はUnity Package Managerからは自動導入されません。上記の依存パッケージを先に導入してください。

UnityのPackage Managerから `Add package from git URL...` を選び、次のURLを指定します。

```text
https://github.com/mia2viw/net.vviw.face-emo-preview-bridge.git
```

同じIDのパッケージが `Packages/net.vviw.face-emo-preview-bridge` に既に配置されているプロジェクトでは、そのパッケージを利用してください。重複して導入する必要はありません。

## 使い方

1. Unityのコンパイル完了後、FaceEmoのウィンドウを開き直します。
2. NDMFのプレビューを有効にして、Sceneビューで色変更の反映を確認します。
3. `Tools > FaceEmo Preview Bridge > 有効` にチェックが付いていれば連携します。
4. 表示が古い場合は `Tools > FaceEmo Preview Bridge > プレビューを再生成` を実行します。
5. 生成済みのExpressionsメニューアイコンを更新するには、FaceEmo側でアイコンを再生成・適用します。手動指定した画像は変更しません。

NDMFの対応表やマテリアル内容の変化を約1秒ごとに確認し、開いているFaceEmoのサムネイルへ更新を要求します。テクスチャの参照を保ったまま画像内容だけが更新される場合やPropertyBlockだけが変わる場合は、手動の再生成を利用してください。表情エディターでは次回のサンプリング時にも反映します。

## 対象と制限

- 確認対象: Unity 2022.3.22f1、FaceEmo 1.7.0、NDMF 1.15.0-beta.4。
- NDMF 1.10以降の `PreviewSession` と、その内部のRenderer対応表を参照します。内部APIやFaceEmoの実装変更で利用できなくなった場合は警告を出します。
- NDMFプレビューで既に完成しているマテリアルを、FaceEmoの一時コピーにだけ割り当てます。元アバター、Prefab、マテリアル資産、AnimationClipは書き換えません。
- シーンにコンポーネントを追加せず、アバタービルド処理も登録しません。メッシュ、BlendShape、ボーン、ギミック設定を変更しません。
- 表情アニメーションに含まれるマテリアル切替や色のアニメーションは、通常どおりサンプリングされます。
- NDMFがプレビューを提供していない機能、まだ準備が完了していない結果、メッシュ・階層・マテリアルスロット構成の変更には対応しません。スロット数が異なる場合、そのRendererへの転送を省略します。
- 有効チェックを外すと、表示用コピーを元アバターのマテリアルへ戻して再描画を要求します。削除する場合は無効化してFaceEmoを閉じてから、このパッケージを削除してください。
- 既存のFaceEmo・NDMF・Harmonyを参照し、本体ファイルやDLLは同梱・改変していません。

利用条件と公式の確認元は `THIRD-PARTY-NOTICES.md` を参照してください。本拡張の自作部分の公開ライセンスは未選定です。

## 検証

2026-12-08、このプロジェクトのUnity上で以下を確認しました。

- 拡張本体とテストコードのコンパイル。
- 4件のテスト: パッチ登録、マテリアル・PropertyBlockの転送と元データ・メッシュの保持、同名兄弟の対応、スロット数不一致の回避。
- 実際のFaceEmoサムネイル描画メソッドへのHarmonyパッチ登録。
- 開いているFaceEmoの表情サムネイルに、NDMFで変更したマテリアルが反映されること。

自動生成メニューアイコンは同じ描画メソッドを利用するため対象です。既存メニュー資産の再生成・上書きはこの検証では実行していません。全ギミックをビルド・実行した検証は行っていません。
