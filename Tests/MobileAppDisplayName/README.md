# ミックステイマー：インストール時の表示名

Unity の `PlayerSettings.productName` は内部名の `MixMaster` を維持します（Editor の既存セーブと PlayerPrefs の保存場所を変更しないため）。ビルド時の iOS の `CFBundleDisplayName` と、Android の生成された Gradle launcher 表示名だけを `ミックステイマー` に変更します。バンドル ID・パッケージ名・署名・セーブキー・課金や広告の ID は変更しません。

## Android 生成ファイルの自動テスト

```sh
dotnet run --project Tests/MobileAppDisplayName/MobileAppDisplayName.csproj
```

実際のビルド後処理と共通のクラスを、標準的な Unity Gradle 構造・文字列参照・ローカライズ・リテラル・ラベル欠落の一時ファイルに対して実行します。

## 実際のビルド確認

- Android: 通常通り Unity から AAB/APK をビルド。Gradle エクスポートの場合は `launcher/src/main/AndroidManifest.xml` の `android:label` が参照する文字列がミックステイマーであることを確認。完成 APK を Android Studio の APK Analyzer で開くか、`aapt dump badging <APK>` で application-label を確認する。
- iOS: 通常通り Xcode プロジェクトを出力。Unity-iPhone ターゲットの Info.plist の Bundle display name（`CFBundleDisplayName`）がミックステイマーであることを確認する。
- 両 OS とも、旧バージョンが入っている端末に上書き更新し、ホーム画面の名前・既存セーブ・購入済み機能を確認する。アンインストールは不要。配信済みアプリの表示名が変わるのは修正版の更新配信以降。
- アイコン名は端末のホーム画面・フォント設定によって省略される場合がある。

参照： [Unity persistentDataPath](https://docs.unity3d.com/6000.1/Documentation/ScriptReference/Application-persistentDataPath.html)、[Unity Android Gradle project structure](https://docs.unity3d.com/6000.1/Documentation/Manual/android-gradle-project-structure.html)、[Apple CFBundleDisplayName](https://developer.apple.com/documentation/bundleresources/information-property-list/cfbundledisplayname)。
