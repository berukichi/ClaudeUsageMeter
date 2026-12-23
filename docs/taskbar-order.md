# タスクバーでの並び(QuickSlot・TrayAudioMixer・Kotoha・Claude Usage Meter)

> **Claude Usage Meter での扱い(2026-12-23)**
> この文書は Kotoha の `docs/taskbar-order.md` の写し。Claude Usage Meter は番号 4 で、並びの順はいちばん外側(`TaskbarOrder.Position` の「そのほか」= 3)。
> ほかの 3 アプリの今の版(版 2)は知らない番号をいちばん外側として扱うので、ほかのアプリを変えなくても、次の並びになる。
> - ふつう: 標準のアイコンから QuickSlot → Kotoha → TrayAudioMixer → Claude Usage Meter
> - 右端・左端を選んだとき: 端から Claude Usage Meter → TrayAudioMixer → Kotoha → QuickSlot
> 版 1 の古いアプリが出ているときは、番号の大きいほうが避けるので、Claude Usage Meter がほかのすべてを避ける。
> ほかの 3 アプリのこの文書にも、そのうちこの段落を足すこと(コードの変更はいらない)。

3 つのアプリは、どれもタスクバーの空いているところに表示を重ねる。同じ場所や隣り合う場所を選んでも重ならないよう、次の決まりに従う。
決まりのコードは各アプリの `Taskbar/TaskbarOrder.cs`(3 アプリで同じものを置く。名前空間だけが違う)。確認は QuickSlot と TrayAudioMixer の `dotnet run --project tests/Placement`。
この文書も 3 つのリポジトリに同じものを置く。変えるときは 3 つとも直す。

## 表示する場所(5 択、3 アプリ共通)

| 値 | 名前 | 中央揃えのとき | 左揃えのとき |
|---|---|---|---|
| 2 | FarLeft(左端) | ウィジェットなどの隣 | アイコンのすぐ右 |
| 0 | Left(標準のアイコンの左隣) | アイコンの左 | アイコンのすぐ右 |
| 1 | Right(標準のアイコンの右隣) | アイコンの右 | アイコンのすぐ右 |
| 3 | FarRight(右端) | 通知領域の隣 | 通知領域の隣 |
| 4 | Center(真ん中) | タスクバーの中央(重なるならずらす) | 同じ |

値は保存と目印に使うので、3 アプリで同じにし、変えない。縦置きのタスクバーでは左=上、右=下。

## 目印

表示のウインドウにウインドウのプロパティ(SetProp)を付ける。

- `beruk.TaskbarStrip` = アプリの番号。QuickSlot=1、TrayAudioMixer=2、Kotoha=3(古い版も読むので変えない。並びの順とは別)
- `beruk.TaskbarStrip.Side` = 選んでいる位置の値 + 1(0 は「付けていない」)。位置を変えたら付け直す
- `beruk.TaskbarStrip.Rule` = 並べ方の決まりの版。今は 2(0 は「付けていない」= 版 1)

`beruk.TaskbarStrip.Side` は TrayAudioMixer 1.2 で追加した。`beruk.TaskbarStrip.Rule` と今の決まり(版 2)は 2026-12-23 の版(3 アプリの `taskbar/unified-position` ブランチ)で入れた。それより前の版(QuickSlot 1.0.2.0 まで、Kotoha 1.0 系、TrayAudioMixer 1.2 まで)は版 1。

## どちらが避けるか(版 2)

2 つのアプリのうち、相手を避けるのは必ず片方だけ(両方が避け合うといつまでも位置が決まらず、どちらも避けないと重なる)。
避けない側が基準の位置(端・アイコン・真ん中)に近いところを取り、避ける側はその外側の、いちばん近い空きに入る。

1. 並びの順は、標準のアイコンに近いほうから QuickSlot → Kotoha → TrayAudioMixer。ふつうは、順があとのほう(外側)が前のほう(内側)を避ける。
2. 例外: 外側のアプリが右端か左端を選んでいるときは、そのアプリが端を取り、内側のアプリが避ける。3 つとも端なら、端から TrayAudioMixer → Kotoha → QuickSlot(どちらでも、標準のアイコンにいちばん近いのは QuickSlot、通知領域にいちばん近いのは TrayAudioMixer)。
3. 相手が版 1(古い版)なら、その相手には版 1 の決まりを使う。さらに、版 1 のアプリが 1 つでも出ていれば、新しい版も全員が版 1 の決まりで並ぶ(新旧が混ざると、避ける向きが 3 つで一周して決まらないことがあるため)。

| 選んだ位置 | 並び(基準の位置から外へ) |
|---|---|
| 右端・左端 | TrayAudioMixer → Kotoha → QuickSlot |
| それ以外 | QuickSlot → Kotoha → TrayAudioMixer |

Kotoha だけを端にしたときも、Kotoha が端を取り、QuickSlot はその内側に入る。

### 版 1(古い決まり)

番号の大きいほうが小さいほうを避ける(QuickSlot → TrayAudioMixer → Kotoha)。ただし TrayAudioMixer が右端か左端を選んでいて、QuickSlot が位置の目印を付けているときは QuickSlot が避ける。QuickSlot 1.0.2.0 までは誰も避けず、Kotoha 1.0 系は QuickSlot と TrayAudioMixer をいつも避ける。

## 並び直し

- 各アプリは、アクティブなウインドウが変わったときと 5 秒ごとに、標準のアイコンとほかのアプリの表示の位置を調べ直す。
- さらに 1 秒ごとに、ほかのアプリの表示の目印と位置だけを見て(軽い)、変わっていればすぐ調べ直す(3 アプリとも)。

## 設定画面

「表示する場所」は 3 アプリとも 1 つのメニュー(5 択)で、選択肢の並びと文言も同じにする。メニューの下に説明文は出さない(説明はヘルプへ)。

| 並び | 値 | 文言 |
|---|---|---|
| 1 | 2 | 左端 |
| 2 | 0 | 標準のアイコンの左隣 |
| 3 | 1 | 標準のアイコンの右隣 |
| 4 | 3 | 右端(通知領域の隣) |
| 5 | 4 | タスクバーの真ん中 |

## 入れた変更(2026-12-23、`taskbar/unified-position` ブランチ)

- 3 アプリ: 並びの順を QuickSlot → Kotoha → TrayAudioMixer(端では TrayAudioMixer → Kotoha → QuickSlot)に変え、決まりの版の目印を足した。古い版が出ているときは全員が古い決まりで並ぶ。Kotoha も、選んでいる位置によって避ける相手を選ぶようにした(QuickSlot・TrayAudioMixer と同じ `TaskbarProbe`)。テストに古い版と混ざったときの確認を足した。
- QuickSlot: `TaskbarPlacement.cs` を TrayAudioMixer / Kotoha と同じもの(ほかのアプリの表示を 1 つずつ避ける版)にし、`TaskbarOrder.cs` を足した。設定を「表示する場所」1 つ(5 択)にまとめ、以前の「左揃えのとき」の設定は最初の起動で引き継ぐ(左揃えなら、アイコンの隣→右隣、真ん中→真ん中、右端→右端)。位置の目印を付け、`TaskbarOrder.Avoids` で避ける相手を選ぶ。「境目の線」の向きは `line.Icons` で決める。1 秒ごとの並び直しを足した。テストは TrayAudioMixer と同じもの。
- Kotoha: 位置の目印を付け、1 秒ごとの並び直しを足した。
- 3 アプリとも、設定画面の「表示する場所」の下の説明文を外した。
