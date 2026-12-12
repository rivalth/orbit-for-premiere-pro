# Teknik denemeler (spike'lar)

Bu klasör, asıl uygulamaya başlamadan önce üç belirsizliği kapatmak için yazılmış
**geçici** deneme kodudur. Ürün kodu değildir; sonuçlar alındıktan sonra öğrenilenler
`src/` altındaki gerçek yardımcı uygulamaya ve `plugin/` altındaki gerçek eklentiye taşınır.

| Deneme | Cevapladığı soru | Parçalar |
| --- | --- | --- |
| **1. Yerel köprü** | UXP eklentisi `ws://127.0.0.1` adresindeki yardımcıya bağlanabiliyor mu? Panel kapalıyken eklenti çalışmaya devam ediyor mu? | `Orbit.Spikes.Bridge` + `uxp-plugin` |
| **2. Premiere API** | 3. parti efektler listede mi? Efekt/geçiş ekleme, Motion ile PiP, sessiz kare dışa aktarma, yüzlerce marker tek adımda çalışıyor mu? | `uxp-plugin` (panel düğmeleri veya köprü konsolu) |
| **4. Ritim marker** | Seçili müzik klibinin dosyası okunup analiz edilebiliyor mu? Yüzlerce marker doğru yere, tek geri alma adımında ekleniyor mu? | `Orbit.Beats` + `Orbit.Spikes.Bridge` + `uxp-plugin` ("Ritim marker" sekmesi) |
| **5. Efekt presetleri** | Premiere'de kayıtlı bir efekt preseti tekerlekten tek hareketle seçili kliplere uygulanabiliyor mu? | `Orbit.Spikes.Core/EffectPresets.cs` + köprü + `uxp-plugin` + tekerlek |
| **3. Tekerlek ve kısayol** | Basılı tuş / basılı sağ tık yakalanıyor mu? Tekerlek odağı Premiere'den çalmadan açılıyor mu? Gönderilen kısayolu Premiere doğru panelde ve Türkçe klavyede doğru tuşla alıyor mu? | `Orbit.Spikes.Wheel` |

Ortak mantık (tekerlek geometrisi, kısayol ayrıştırma, JSON-RPC) `Orbit.Spikes.Core` içinde,
birim testleri `Orbit.Spikes.Tests` içinde.

## Gerekenler

- **Mac'te geliştirme:** .NET 10 SDK, Premiere Pro 25.6+ (tercihen 26.3+), [UXP Developer Tool](https://developer.adobe.com/premiere-pro/uxp/introduction/essentials/dev-tools/) 2.2+.
- **Windows'ta test:** Hiçbir şey kurmanız gerekmez. Her PR ve `main` derlemesinde GitHub Actions
  `orbit-spikes-win-x64-<numara>` adlı bir paket üretir: üç `.exe`, `uxp-plugin` klasörü ve bu dosya.
  PR sayfasında **Checks → CI → Summary → Artifacts** altından indirin.
  Premiere Pro 25.6+ ve UXP Developer Tool gerekir.

## Çalıştırma

```bash
# Testler (her yerde)
dotnet test --solution Orbit.slnx

# Deneme 4: ritim analizini Premiere'siz dene (Mac'te de çalışır)
dotnet run --project src/Orbit.Beats.Cli -c Release -- ~/Music/sarki.mp3 --click ~/Desktop/kontrol.wav

# Deneme 1+2: köprü sunucusu (Mac veya Windows)
dotnet run --project spikes/Orbit.Spikes.Bridge          # eşleştirme kodu ekrana yazılır
dotnet run --project spikes/Orbit.Spikes.Bridge -- --no-pairing

# Deneme 3: tekerlek (Windows'ta gerçek kanca, Mac'te "sahte mod")
dotnet run --project spikes/Orbit.Spikes.Wheel
dotnet run --project spikes/Orbit.Spikes.Wheel -- --demo  # tekerleği kendiliğinden açar
```

Windows paketinde aynısı: `Orbit.Spikes.Bridge.exe`, `Orbit.Spikes.Wheel.exe`, `orbit-beats.exe`.

UXP eklentisini yüklemek için: UXP Developer Tool → **Add Plugin** → `spikes/uxp-plugin/manifest.json`
→ **Load**. Premiere'de **Window → UXP Plugins → Orbit Spike** paneli açılır. Panelde iki sekme var:
**Ritim marker** (Deneme 4) ve **Denemeler** (Deneme 2 düğmeleri).

Her iki program da gönderilebilir bir günlük dosyası yazar (yolu ilk satırda yazılır):
`%TEMP%\orbit-spike-bridge-*.log`, `%TEMP%\orbit-spike3-*.log` (Mac'te `$TMPDIR`).
Test bitince bu dosyaları paylaşmanız yeterli.

## Efekt presetleri nasıl uygulanıyor

Premiere efekt presetlerine klavye kısayolu atanamıyor ve UXP API'de (27.0 dahil) "preset uygula"
çağrısı yok. Bu yüzden Orbit presetin kendisini okuyor:

1. Köprü, Premiere'in preset dosyasını okur:
   `Belgeler/Adobe/Premiere Pro/<sürüm>/Profile-<kullanıcı>/Effect Presets and Custom Items.prfpset`
   (Windows ve Mac'te aynı yer; en yeni sürüm seçilir). Dışa aktarılmış tek bir `.prfpset` de olur.
2. Bu XML dosyasında her efektin match name'i ve tüm parametre değerleri, keyframe'leri vardır.
   Köprü bunları JSON olarak eklentiye gönderir.
3. Eklenti seçili her video klibe efektleri ekler ve değerleri **tek geri alma adımında** ayarlar.
   Motion, Opacity gibi her klipte zaten olan efektlerde yeni kopya eklemez, mevcut olanı değiştirir.

**Aktarılamayanlar** (UXP buna izin vermiyor): Lumetri eğrileri, LUT/Look dosyası seçimi ve bazı
3. parti eklentilerin özel arayüz verileri. Köprü bunları uygulamadan önce `WARN` satırında ve
`presetinfo` çıktısında `NOT APPLIED` olarak adıyla yazar; sessizce atlanmaz.

Köprü komutları:

```text
presets [filtre]        presetleri listele (klasör/ad ve içindeki efektler)
presetinfo <ad>         presetin içeriği; uygulanamayacak değerler "NOT APPLIED"
preset <ad>             seçili kliplere uygula
pin <ad> / unpin <ad>   tekerleğin "Presetler" düzenine ekle / çıkar (en fazla 12)
pins                    sabitlenmiş presetler
presetfile <yol>        başka bir .prfpset kullan (veya köprüyü --presets <yol> ile başlatın)
```

`pin` ile eklenen presetler, tekerlek bir sonraki açılışında fare tekerleğiyle geçilen yeni bir
**Presetler** düzeninde görünür. Preset dilimi kısayol göndermez: tekerlek köprüye
(`127.0.0.1`, uygulama verisindeki rastgele belirteçle) "bu preseti uygula" der, köprü de eklentiye.
Bu yüzden köprü açık ve panel bağlı olmalıdır.

## Mac'te yapılabilecek testler

1. **Deneme 1 (Mac tarafı):** Köprüyü çalıştırın, eklentiyi yükleyin, panelde kodu girip **Bağlan**.
   Köprüde `Plugin paired and connected` görünmeli. macOS şifresiz `ws://` bağlantısını engellerse
   panel günlüğünde `WebSocket error` ve ardından `HTTP ... failed` / `HTTP ... -> 200` satırı çıkar:
   bu satırı not edin, en önemli bulgu budur.
2. **Deneme 4 tamamen Mac'te yapılabilir:** hem komut satırı aracı hem panel. Aşağıdaki "Deneme 4" listesi aynen geçerli (Media Foundation maddesi hariç; Mac'te m4a/mp4 `afconvert` ile çözülür).
3. **Deneme 2 tamamen Mac'te yapılabilir:** Aşağıdaki Windows listesinin "Deneme 2" bölümü aynen geçerli.
4. **Deneme 3 arayüzü:** `--demo` ile veya **Tekerleği fare ile dene** düğmesiyle tekerleği açın;
   fareyle dilim seçin, tekerlek düğmesiyle düzen değiştirin, Esc ile iptal edin. Kısayollar Mac'te
   gönderilmez, günlüğe `[mock] would send ...` yazılır.

5. **Deneme 5 tamamen Mac'te yapılabilir:** Aşağıdaki "Deneme 5" listesi aynen geçerli. Tekerlek
   sahte modda da preset dilimini köprüye gönderir; yani tekerlekten preset uygulamak da Mac'te denenebilir.

## Windows test listesi

Her maddenin sonucunu (geçti / kaldı + günlükteki ilgili satır) not edin.
Testleri **Türkçe Q klavye düzeninde** yapın; en az bir kez de İngilizce (ABD) düzende tekrarlayın.

### Deneme 1: yerel köprü

- [ ] `Orbit.Spikes.Bridge.exe` açılıyor, eşleştirme kodu yazıyor. Windows Güvenlik Duvarı sorusu **çıkmamalı** (yalnız 127.0.0.1 dinlenir). Çıkarsa not edin.
- [ ] Panelde kod girilip **Bağlan**'a basılınca köprüde `Plugin paired and connected` ve panel durumunda yeşil **Bağlı (127.0.0.1)** görünüyor. `localhost` ile bağlandıysa onu not edin.
- [ ] Köprüde `status` yazın: heartbeat sayısı artıyor.
- [ ] **Panel kapalıyken çalışma:** Panel sekmesini kapatın (X). 30 sn bekleyin, `status` yazın. Heartbeat artmaya devam ediyor mu, yoksa `No heartbeat for ...` / `Plugin disconnected` mı çıktı? Paneli tekrar açınca ne oluyor?
- [ ] **Panel başka sekmenin arkasında:** Paneli bir panel grubuna yerleştirip başka sekmeyi öne alın. Heartbeat sürüyor mu?
- [ ] Premiere'i kapatıp açın: eklenti eşleştirme kodu istemeden (kayıtlı belirteçle) yeniden bağlanıyor mu? (Köprüyü kapatmadan yapın.)
- [ ] Köprüyü kapatıp yeniden açın: panel kendiliğinden tekrar bağlanmayı deniyor mu? (Yeni oturum yeni kod ister, bu beklenen davranış.)

### Deneme 2: Premiere API (köprü konsolundan veya panel düğmelerinden)

Bir proje ve sekans açın, timeline'a en az bir video ve bir müzik klibi koyun.

- [ ] `probe`: tüm satırlar `PASS` mi? `Premiere x.y, lockedAccess=true` satırındaki sürümü not edin.
- [ ] `effects`: toplam efekt sayısı ve **`look third party` sayısı**. Yüklü bir 3. parti efekt paketi varsa (Red Giant, BCC, Sapphire, FilmConvert...) listede görünüyor mu? Kaydedilen JSON dosyasını paylaşın.
- [ ] Bir video klibi seçin, `apply AE.ADBE Mosaic` (veya listeden herhangi biri): efekt Effect Controls'ta görünüyor, **tek Ctrl+Z ile geri alınıyor**.
- [ ] Bir 3. parti efektle de `apply <matchName>` deneyin.
- [ ] `transitions` ve ardından `transition <matchName>`: geçiş klibin sonuna ekleniyor mu?
- [ ] `motion`: Motion parametre adları ve değerleri. **Position değeri piksel mi, 0–1 arası mı?**
- [ ] `pip tr`, `pip bl`, `pip reset`: klip köşeye küçülüyor ve geri dönüyor mu? Premiere arayüzü Türkçe ise parametre adları farklı olabilir; hata verirse `motion` çıktısını paylaşın.
- [ ] `marker Test`: playhead'e marker ekleniyor.
- [ ] `markers 300 0.5`: 300 marker tek işlemde ekleniyor mu, kaç ms sürüyor (`ms` alanı), tek Ctrl+Z hepsini siliyor mu?
- [ ] `frame`: PNG dosyası diyalog açılmadan yazılıyor mu? (`path` alanındaki dosyayı açın.)
- [ ] Müzik klibini seçip `selection`: `mediaPath`, `startSeconds`, `inPointSeconds`, `speed` dolu mu? (Ritme göre marker özelliği için gerekli.)

### Deneme 4: ritim marker

Ayrıntılar: [`docs/beat-markers.md`](../docs/beat-markers.md) (pakette `beat-markers.md`).
Köprüyü başlatıp panele bağlanın, **Ritim marker** sekmesine geçin. Timeline'a bir müzik klibi (mp3, wav, m4a)
koyun; bir kısmını kırpıp (in noktası 0 olmasın) timeline'da 0'dan farklı bir yere taşıyın.

- [ ] Klibi seçip **Seçili müzik klibini al**: klip adı, dosya ve timeline aralığı görünüyor, birkaç saniyede BPM ve marker sayısı geliyor. Köprü günlüğündeki `beats.plan ... decode ... analysis ...` satırını not edin.
- [ ] BPM, şarkının bilinen temposuyla uyuşuyor mu (ya da yarısı / iki katı mı)? Yarısı / iki katıysa alternatif tempo düğmesine basınca düzeliyor mu?
- [ ] **Marker ekle**: marker'lar vuruşlara oturuyor mu? Birkaç tanesine yakınlaşıp dalga formundaki darbeyle karşılaştırın; kayma varsa yaklaşık kaç ms (ileri / geri)?
- [ ] Klip kırpılmış ve kaydırılmışken marker'lar klibin içinde ve doğru yerde mi (klip dışına taşan yok)?
- [ ] Tek **Ctrl+Z** tüm marker'ları siliyor mu? (Renkler ayrı adım: ilk Ctrl+Z renkleri, ikincisi marker'ları geri alır.)
- [ ] Ölçü başları kırmızı mı, doğru vuruşta mı? Değilse "1"i kaydır ile kaç adım düzeltildi?
- [ ] Ayar değiştirince (Neye göre, Sıklık, Kaydırma...) marker sayısı anında güncelleniyor mu?
- [ ] **Klip marker'ı** seçeneği: marker'lar klibin üzerinde görünüyor, klibi taşıyınca birlikte taşınıyor mu?
- [ ] Klibin hızını %200 yapın (Speed/Duration), tekrar **Seçili müzik klibini al** + **Marker ekle**: marker'lar hâlâ vuruşlarda mı?
- [ ] **Orbit marker'larını sil**: yalnız Orbit'in eklediği marker'lar siliniyor, elle eklenenler kalıyor mu?
- [ ] Bir **mp4/mov** video klibinin sesiyle deneyin (Windows'ta Media Foundation ile çözülmeli).
- [ ] 5 dakikadan uzun bir şarkı: analiz süresi ve marker ekleme süresi (panel günlüğünde `ms`).

Ayrıca pakette `orbit-beats.exe` var: `orbit-beats.exe sarki.mp3 --click kontrol.wav` şarkının üzerine
marker'larda tık sesi ekler; dinleyerek kontrol edebilirsiniz.

### Deneme 3: tekerlek, kanca ve kısayol gönderme

`Orbit.Spikes.Wheel.exe`'yi açın. Varsayılan tetik tuşu **1'in solundaki tuş** (Türkçe Q'da `"`).

**Kanca ve tekerlek**
- [ ] Premiere öndeyken tetik tuşunu basılı tutun: tekerlek imlecin altında açılıyor. Günlükte `focus KEPT` yazmalı. **`STOLEN` yazıyorsa en kritik bulgu budur.**
- [ ] Bırakmadan fareyle bir dilime gidin: dilim vurgulanıyor. Bırakınca araç çalışıyor.
- [ ] Merkezde bırakma ve Esc: hiçbir şey olmadan kapanıyor.
- [ ] Tekerlek açıkken fare tekerleği: "Kurgu" ↔ "Geçiş ve gezinme" düzeni değişiyor, Premiere timeline'ı kaymıyor.
- [ ] Premiere arkadayken (ör. Not Defteri öndeyken) tetik tuşu normal davranıyor, tekerlek açılmıyor.
- [ ] Sağ tuşu **kısa** tıklayın: Premiere'in normal sağ tık menüsü açılıyor. **Basılı tutun** (200 ms'den uzun): tekerlek açılıyor, bırakınca araç çalışıyor ve sağ tık menüsü **açılmıyor**.
- [ ] Ekranın köşesinde açın: tekerlek ekran içine kayıyor. İki monitör varsa (farklı ölçeklerle, ör. %100 ve %150) her ikisinde de doğru yerde açılıyor.
- [ ] **Yavaş kanca testi (1,5 sn)** düğmesine basıp fareyi oynatın: birkaç saniye içinde günlükte `reinstalling (cursor moved but no mouse event ...)` ve ardından kanca tekrar çalışıyor mu?

**Premiere'e kısayol gönderme** (her biri için Premiere'de beklenen sonucu kontrol edin)
- [ ] Kes (Ctrl+K), Ripple delete (Shift+Delete), Marker (M), In (I), Out (O), Kare dışa aktar (Ctrl+Shift+E).
- [ ] **Lift (`;`) ve Extract (`'`) Türkçe Q'da:** Önce "Noktalama tuşlarını ... çöz" **açık**, sonra **kapalı** deneyin. Hangisinde Premiere tepki veriyor? Günlükteki `VK 0x..` satırlarını paylaşın.
- [ ] Odak testi: Project panelini tıklayıp odağı oraya verin, sonra tekerlekten **Kes**'i seçin. Kesim yapılıyor mu? Ardından "Timeline gerektiren araçlardan önce Shift+3 gönder" kutusunu işaretleyip tekrarlayın.
- [ ] Tetik olarak Ctrl'li bir tuş kullanmadığımız hâlde, tekerlek açıkken Ctrl/Shift basılıyken bırakma: günlükte `released held modifiers` görünüyor ve yanlış kısayol gitmiyor.
- [ ] **Tuş testi** düğmesi: Not Defteri'ni öne alın, 3 sn içinde `;'\m` yazılmalı. Türkçe Q'da ne yazıldığını not edin.
- [ ] **Yönetici testi:** Premiere'i "Yönetici olarak çalıştır" ile açın. Tekerlekten bir araç seçin: günlükte `ELEVATED` ve `UIPI` uyarısı çıkmalı, kısayol gitmemeli. (Beklenen davranış; amaç algılandığını görmek.)
- [ ] Antivirüs / SmartScreen uyarısı çıktı mı? Çıktıysa metnini not edin.

### Deneme 5: efekt presetleri

Hazırlık: Premiere'de sık kullandığınız preseti hazır tutun. Ayrıca karşılaştırma için bir tane
**basit** preset kaydedin (ör. Gaussian Blur 25 + Motion Scale 120 ve Position değişik) ve bir tane
**animasyonlu** preset (ör. Scale için 2 keyframe). Kaydederken Preset Type'ı not edin (Scale / Anchor to In / Anchor to Out).

- [ ] Köprü açılışında `Effect presets: ...prfpset` satırı doğru dosyayı gösteriyor. `presets` tüm presetlerinizi klasörleriyle listeliyor.
- [ ] `presetinfo <ad>`: değerler Effect Controls'takiyle aynı mı? `NOT APPLIED` satırı var mı?
- [ ] Bir klip seçip `preset <ad>`: efektler ekleniyor ve değerler Premiere'in kendi uygulamasıyla aynı. **Karşılaştırma:** aynı preseti Effects panelinden başka bir klibe sürükleyin, Effect Controls'u yan yana kontrol edin.
- [ ] Köprü satırında `1 undo step(s)` mı `2 undo step(s)` mu yazıyor? **Tek Ctrl+Z** hepsini geri alıyor mu? (2 ise eklenti değerleri efekti ekledikten sonra ayarlamak zorunda kalmış demektir; not edin.)
- [ ] `points=pixels` mı `normalized` mı? Position/Anchor Point değerleri doğru yerde mi?
- [ ] Renk parametresi olan bir efekt (ör. Tint, Fill): renk doğru mu?
- [ ] Animasyonlu preset: keyframe'ler klibin doğru yerinde mi (Scale tipinde klip boyuna yayılmalı, In tipinde baştan, Out tipinde sondan)? Hold/Bezier keyframe'ler aynı tipte mi?
- [ ] Motion içeren preset: klibe **ikinci bir Motion eklenmeden** mevcut Motion değişiyor mu?
- [ ] Birden fazla klip seçiliyken: hepsine uygulanıyor, yine tek Ctrl+Z.
- [ ] 3. parti efekt içeren bir preset (varsa): uygulanıyor mu?
- [ ] Lumetri preseti (varsa): temel ayarlar (Exposure, Contrast, Saturation...) geliyor mu? Eğri/LUT kısmı için uyarı görünüyor mu?
- [ ] Premiere arayüzü Türkçe iken, İngilizce arayüzde kaydedilmiş bir preset (veya tersi) çalışıyor mu? `skipped` satırlarını paylaşın.
- [ ] `pin <ad>`, sonra tekerleği açın, fare tekerleğiyle **Presetler** düzenine geçin, presete bırakın: klip seçiliyken uygulanıyor. Tekerlek günlüğünde `preset: '...' applied in ... ms` yazmalı. Ne kadar sürdüğünü not edin.
- [ ] Köprü kapalıyken preset dilimi seçilince tekerlek günlüğünde anlaşılır bir hata çıkıyor, Premiere'de hiçbir şey olmuyor.
- [ ] Premiere'de yeni bir preset kaydedin, köprüyü yeniden başlatmadan `presets`: yenisi listede.

### Test ortamı bilgisi

Sonuçlarla birlikte şunları da yazın: Windows sürümü (Parallels/ARM mı, gerçek x64 mü), Premiere sürümü,
Premiere arayüz dili, klavye düzeni, ekran ölçekleri.
