# Serialized Interface Field

インターフェース型のフィールドに、そのインターフェースを実装したコンポーネントや ScriptableObject を Inspector から割り当てる Unity パッケージです。C# コードでは元のインターフェース型をそのまま使えます。

## 導入

対応バージョンは **Unity 6000.6.12f1** です。Mono.Cecil は Unity Package Manager が依存パッケージとして解決します。

1. Unity の **Window → Package Management → Package Manager** を開きます。
2. **+ → Install package from disk** を選び、このパッケージの `package.json` を指定します。
3. 独自の `.asmdef` に利用側のコードがある場合は、Assembly Definition References に `SerializedInterfaceField.Runtime` を追加します。通常の `Assembly-CSharp` は自動で参照します。

Git から導入する場合は、Package Manager の **+ → Install package from git URL** を選び、このリポジトリの HTTPS URL の末尾に `#v0.1.0` を付けて入力します。

旧版を `Assets` にコピーして利用している場合は、二重に読み込まないよう、既存の本体を外してからインストールします。

## 使い方

```csharp
using System.Collections.Generic;
using SerializedInterfaceField;
using UnityEngine;

public interface IAction
{
    void Run();
}

public class ActionRunner : MonoBehaviour
{
    [SerializeField] private IAction action;
    [SerializeField] private IAction[] actions;
    [SerializeField] private List<IAction> actionList;

    [SerializeInterfaceDictionary]
    private Dictionary<string, IAction> actionsByName;

    [SerializeInterfaceDictionary]
    private Dictionary<IAction, string> namesByAction;
}
```

辞書にインターフェース型のキーや値を使う場合は、`[SerializeInterfaceDictionary]` を付けます。Asset のフィールドにはプロジェクト内の参照を、シーンのコンポーネントには Inspector が許可するシーン参照も割り当てられます。

**Interface References** サンプルは Package Manager の **Samples → Import** から取り込めます。GameObject に `InterfaceReferenceExample` と `ExampleAction` を追加し、`ExampleAction` を参照欄に割り当てます。シーンを保存して開き直し、コンポーネントのメニューから **Check Restored References** を実行すると、復元された参照と要素数を Console で確認できます。

## 対応範囲

- 単体のインターフェース参照、一次元配列、`List<T>`、キーまたは値にインターフェースを使う `Dictionary<TKey, TValue>`。
- Inspector に型名付きの空欄を表示し、代入時にインターフェースへの適合を検証します。参照ピッカーの候補一覧は Unity Editor の検索に従います。
- 辞書は専用の2列 Drawer で表示します。`[DictionaryDisplay]` のキー名、値名、列幅に対応します。列ソート、レイアウト切り替え、複数選択編集は未対応です。
- `static`、`readonly`、`const`、`[NonSerialized]`、`[SerializeReference]` のフィールドは変換対象外です。
- 既存の `ISerializationCallbackReceiver` 実装との合成、ジェネリックな継承階層、アセンブリをまたいだ変換済みフィールドの復元連鎖はサポート対象外です。

## 保存と復元

コンパイル時に ILPostProcessor が保存用フィールドを生成します。Unity はそこにオブジェクト参照を保存し、デシリアライズ時に元のフィールドへ参照を復元します。保存用フィールド名は宣言元のアセンブリ名、型名、フィールド名に基づくため、型やアセンブリを移動する際は既存シーンと Prefab のデータを確認してください。フィールド名の変更には `[FormerlySerializedAs]` を使えます。

## License

[MIT License](LICENSE.md)
