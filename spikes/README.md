# Teknik denemeler (spike'lar)

Bu klasör, asıl uygulamaya başlamadan önce üç belirsizliği kapatmak için yazılmış
**geçici** deneme kodudur. Ürün kodu değildir; sonuçlar alındıktan sonra öğrenilenler
`src/` altındaki gerçek yardımcı uygulamaya ve `plugin/` altındaki gerçek eklentiye taşınır.

| Deneme | Cevapladığı soru | Parçalar |
| --- | --- | --- |
| **1. Yerel köprü** | UXP eklentisi `ws://127.0.0.1` adresindeki yardımcıya bağlanabiliyor mu? Panel kapalıyken eklenti çalışmaya devam ediyor mu? | `Orbit.Spikes.Bridge` + `uxp-plugin` |
| **2. Premiere API** | 3. parti efektler listede mi? Efekt/geçiş ekleme, Motion ile PiP, sessiz kare dışa aktarma, yüzlerce marker tek adımda çalışıyor mu? | `uxp-plugin` (panel düğmeleri veya köprü konsolu) |
| **3. Tekerlek ve kısayol** | Basılı tuş / basılı sağ tık yakalanıyor mu? Tekerlek odağı Premiere'den çalmadan açılıyor mu? Gönderilen kısayolu Premiere doğru panelde ve Türkçe klavyede doğru tuşla alıyor mu? | `Orbit.Spikes.Wheel` |

Ortak mantık (tekerlek geometrisi, kısayol ayrıştırma, JSON-RPC) `Orbit.Spikes.Core` içinde,
birim testleri `Orbit.Spikes.Tests` içinde.

## Gerekenler

- **Mac'te geliştirme:** .NET 10 SDK, Premiere Pro 25.6+ (tercihen 26.3+), [UXP Developer Tool](https://developer.adobe.com/premiere-pro/uxp/introduction/essentials/dev-tools/) 2.2+.
- **Windows'ta test:** Hiçbir şey kurmanız gerekmez. Her PR ve `main` derlemesinde GitHub Actions
  `orbit-spikes-win-x64-<numara>` adlı bir paket üretir: iki `.exe`, `uxp-plugin` klasörü ve bu dosya.
  PR sayfasında **Checks → CI → Summary → Artifacts** altından indirin.
  Premiere Pro 25.6+ ve UXP Developer Tool gerekir.

## Çalıştırma

```bash
# Testler (her yerde)
dotnet test --solution spikes/Orbit.Spikes.slnx

# Deneme 1+2: köprü sunucusu (Mac veya Windows)
dotnet run --project spikes/Orbit.Spikes.Bridge          # eşleştirme kodu ekrana yazılır
dotnet run --project spikes/Orbit.Spikes.Bridge -- --no-pairing

# Deneme 3: tekerlek (Windows'ta gerçek kanca, Mac'te "sahte mod")
dotnet run --project spikes/Orbit.Spikes.Wheel
dotnet run --project spikes/Orbit.Spikes.Wheel -- --demo  # tekerleği kendiliğinden açar
```

Windows paketinde aynısı: `Orbit.Spikes.Bridge.exe`, `Orbit.Spikes.Wheel.exe`.

UXP eklentisini yüklemek için: UXP Developer Tool → **Add Plugin** → `spikes/uxp-plugin/manifest.json`
→ **Load**. Premiere'de **Window → UXP Plugins → Orbit Spike** paneli açılır.

Her iki program da gönderilebilir bir günlük dosyası yazar (yolu ilk satırda yazılır):
`%TEMP%\orbit-spike-bridge-*.log`, `%TEMP%\orbit-spike3-*.log` (Mac'te `$TMPDIR`).
Test bitince bu dosyaları paylaşmanız yeterli.

## Mac'te yapılabilecek testler

1. **Deneme 1 (Mac tarafı):** Köprüyü çalıştırın, eklentiyi yükleyin, panelde kodu girip **Bağlan**.
   Köprüde `Plugin paired and connected` görünmeli. macOS şifresiz `ws://` bağlantısını engellerse
   panel günlüğünde `WebSocket error` ve ardından `HTTP ... failed` / `HTTP ... -> 200` satırı çıkar:
   bu satırı not edin, en önemli bulgu budur.
2. **Deneme 2 tamamen Mac'te yapılabilir:** Aşağıdaki Windows listesinin "Deneme 2" bölümü aynen geçerli.
3. **Deneme 3 arayüzü:** `--demo` ile veya **Tekerleği fare ile dene** düğmesiyle tekerleği açın;
   fareyle dilim seçin, tekerlek düğmesiyle düzen değiştirin, Esc ile iptal edin. Kısayollar Mac'te
   gönderilmez, günlüğe `[mock] would send ...` yazılır.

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

### Test ortamı bilgisi

Sonuçlarla birlikte şunları da yazın: Windows sürümü (Parallels/ARM mı, gerçek x64 mü), Premiere sürümü,
Premiere arayüz dili, klavye düzeni, ekran ölçekleri.
