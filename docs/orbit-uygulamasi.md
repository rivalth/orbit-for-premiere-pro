# Orbit uygulaması (MVP)

Orbit iki parçadır:

| Parça | Nerede | Ne yapar |
| --- | --- | --- |
| **Orbit.exe** | `src/Orbit.Helper` | Sistem tepsisinde çalışır. Tetik tuşunu veya basılı sağ tıkı yakalar, imlecin altında tekerleği açar, seçilen aracı çalıştırır. Premiere paneli için yalnız `127.0.0.1` üzerinden dinler. |
| **Orbit paneli** | `plugin/` | Premiere içindeki UXP eklentisi. Kısayolu olmayan işleri (efekt preseti, PiP, ritim marker) Premiere API'siyle yapar. |

Kısayolu olan her şey (kes, ripple delete, lift, marker, in/out, kare dışa aktar...) Premiere'in
kendi kısayoluyla gönderilir; bunlar için panelin açık olması gerekmez.

## Kullanım

1. `OrbitSetup-<sürüm>-win-x64.exe` ile kurun (yönetici izni gerekmez). Son sayfada
   **Premiere Pro panelini kur** işaretliyse Orbit, Creative Cloud'un eklenti yükleyicisiyle paneli kurar
   ve sonucu bir pencerede söyler (yönetici izni isteyebilir). Sonra Premiere'i yeniden başlatın.
   Kurulmadıysa **Ayarlar > Premiere paneli > Paneli Premiere'e kur** ile tekrar deneyin.
2. Orbit açılınca **Premiere paneli** sekmesinde 6 haneli bir kod görürsünüz. Premiere'de
   **Pencere > UXP Eklentileri > Orbit** panelini açın, kodu yazıp **Bağlan**'a basın. Bir kez yeterli.
3. Premiere öndeyken **1'in solundaki tuşu** (Türkçe Q'da `"`) ya da **sağ tıkı** basılı tutun,
   bir dilime doğru kaydırıp bırakın.
   - Fare tekerleği düzenler arasında geçer (Kurgu → Geçiş ve gezinme → Panel → Presetler).
   - **Esc** ya da ortada bırakmak iptal eder. Kısa sağ tık normal sağ tık olarak kalır.
4. Tepsi simgesinin menüsü: Ayarlar, eşleştirme kodu, Duraklat, Windows ile başlat,
   settings.json'u aç, günlük klasörü, Çıkış.

### Hazır düzenler

| Düzen | Dilimler |
| --- | --- |
| **Kurgu** | Kes (Ctrl+K), Ripple delete (Shift+Delete), Lift (;), Extract ('), Marker (M), In (I), Out (O), Kare dışa aktar (Ctrl+Shift+E) |
| **Geçiş ve gezinme** | Video geçişi, Ses geçişi, Tüm izleri kes, Geri al, Oynat/durdur, In'e git, Out'a git, Sekansa sığdır |
| **Panel** (panel gerekir) | Ritim marker, PiP sağ üst / sağ alt / sıfırla / sol alt / sol üst (dilimler köşelere bakar) |
| **Presetler** | Ayarlar > Efekt presetleri'nde işaretlediğiniz en çok 12 preset |

Kısayollar Premiere'in Windows varsayılanlarıdır. Premiere'de kısayolları değiştirdiyseniz
settings.json'da da değiştirin.

## Dosyalar

| Dosya | Yer |
| --- | --- |
| Ayarlar ve düzenler | `%APPDATA%\Orbit\settings.json` |
| Eşleşmiş paneller | `%APPDATA%\Orbit\paired-panels.txt` |
| Günlük (son 7 gün) | `%LOCALAPPDATA%\Orbit\logs\orbit-YYYYMMDD.log` |
| Windows ile başlat | `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` → `Orbit` (kurulum sihirbazıyla aynı değer) |

### Panel görünmüyorsa

1. Premiere Pro sürümü 25.6 veya üstü mü? (Help > About Premiere Pro)
2. Orbit > Ayarlar > Premiere paneli > **Kurulu mu?** ne diyor? Kurulu değilse **Paneli Premiere'e kur**.
3. Creative Cloud masaüstü uygulamasında **Eklentiler (Stock ve Pazar Yeri > Eklentiler)** listesinde Orbit var mı?
4. Premiere'i tamamen kapatıp açtıktan sonra **Window > UXP Plugins > Orbit**.
5. Hâlâ yoksa: **Ayarlar > Premiere paneli > Manifest klasörünü aç** (ya da sürüm sayfasındaki
   `Orbit-panel-<sürüm>.zip`'i ayıklayın). UXP Developer Tool > Add Plugin ile o `manifest.json`'u seçip Load deyin
   (Premiere'de Developer Mode açık olmalı). Günlükteki `panel:` satırlarını issue'ya ekleyin.

## settings.json

Tekerlek düzenleyici gelene kadar düzenler bu dosyada düzenlenir. Kaydettiğiniz anda Orbit
yeniden yükler; hatalı satırlar atlanır ve **Ayarlar > Düzenler**'de uyarı olarak görünür.
Dosya bozuksa Orbit onu ezmez, varsayılanlarla çalışır. Yorum (`//`) ve sondaki virgül serbesttir.

```jsonc
{
  "trigger": {
    "key": "VK:0xC0",              // ya da "F8", "F13", "ScrollLock", "Pause"
    "rightClick": true,
    "rightClickHoldMs": 200,
    "onlyWhenPremiereIsForeground": true
  },
  "keys": {
    "focusTimelineFirst": false,   // needsTimeline araçlarından önce Shift+3 gönder
    "focusTimelineShortcut": "Shift+3",
    "resolvePunctuationFromLayout": true
  },
  "bridge": { "port": 52741 },     // panel manifesti yalnız bu portu açar; değiştirmeyin
  "layouts": [
    {
      "name": "Benim",
      "tools": [                    // 2–12 dilim, ilki saat 12'de, saat yönünde
        { "label": "Kes", "shortcut": "Ctrl+K", "needsTimeline": true },
        { "label": "Bulanık", "preset": "Benim presetlerim/Bulanık", "color": "#4C9AFF" },
        { "label": "PiP", "command": "pip.apply", "args": { "corner": "tr" } }
      ]
    }
  ],
  "pinnedPresets": ["Benim presetlerim/Yumuşak zoom"],
  "presetFile": null               // boş: Premiere'in kendi preset dosyası
}
```

Bir dilimde `shortcut`, `preset` ya da `command` alanlarından **yalnız biri** olur.

Panel komutları (`command`):

| Komut | Argümanlar | Ne yapar |
| --- | --- | --- |
| `pip.apply` | `corner`: `tl`, `tr`, `bl`, `br`, `reset` | Seçili video klibi %50 ölçekleyip köşeye taşır (tek geri alma adımı) |
| `beats.applyToSelection` | | Seçili müzik klibini analiz edip panelin Ritim marker sekmesindeki son ayarlarla marker ekler |
| `effects.apply` | `matchName` | Seçili kliplere efekt ekler (eşleşme adları: Tanılama > Efektleri listele) |
| `transitions.apply` | `matchName`, `atStart` | Seçili klibe video geçişi ekler |
| `markers.addAtPlayhead` | `name` | Playhead'e sekans marker'ı ekler |
| `export.frame` | | Playhead'deki kareyi diyalogsuz PNG olarak geçici klasöre kaydeder |

## Mac'te geliştirme

```bash
dotnet test --solution Orbit.slnx
dotnet run --project src/Orbit.Helper              # sahte mod: genel kısayol yok
dotnet run --project src/Orbit.Helper -- --demo-wheel --layout 0
```

Mac'te tepsi simgesi, ayarlar penceresi, tekerlek çizimi, ayar dosyası, köprü ve panel bağlantısı
çalışır. Genel kısayol, sağ tık yakalama ve tuş gönderme yalnız Windows'ta vardır.

## Windows test listesi

Sonuçları ve `%LOCALAPPDATA%\Orbit\logs` içindeki günlüğü bir issue'ya ekleyin.
Windows sürümü, Premiere sürümü, Premiere arayüz dili ve klavye düzeni de yazılsın.

**Kurulum**
1. CI'ın ürettiği `orbit-ci-<n>` paketindeki `OrbitSetup-...exe` yönetici izni istemeden kuruluyor mu?
   SmartScreen uyarısı "Ek bilgi > Yine de çalıştır" ile geçiliyor mu?
2. Son sayfada Orbit açılıyor ve Ayarlar penceresi **Premiere paneli** sekmesinde mi?
3. **Premiere panelini kur** seçeneği Creative Cloud'u açıp `Orbit.ccx`'i kuruyor mu?
   Kurmuyorsa UXP Developer Tool ile `plugin/manifest.json` yüklenebiliyor mu? (Hangisi olduğunu yazın.)
4. Tepsi simgesi görünüyor mu, menüdeki tüm öğeler çalışıyor mu? Simgeye tıklamak ayarları açıyor mu?
5. Orbit.exe'yi ikinci kez çalıştırınca ikinci kopya açılmıyor, var olanın penceresi öne geliyor mu?

**Başlangıç**
6. Kurulumda "Windows'ta oturum açınca başlat" işaretliyse, oturumu kapatıp açınca Orbit pencere
   göstermeden tepside başlıyor mu?
7. Tepsi menüsündeki **Windows ile başlat** onay işareti kurulumdaki seçimle aynı mı; kapatıp açınca kalıcı mı?

**Tekerlek**
8. Premiere öndeyken tetik tuşu ve basılı sağ tık tekerleği açıyor mu? Premiere arka plandayken açmıyor mu?
9. Tekerlek açılınca Premiere odağını koruyor mu (kısayollar doğru panele gidiyor mu)?
10. **Kurgu** düzeninde her dilimi deneyin: Kes, Ripple delete, Lift, Extract, Marker, In, Out,
    Kare dışa aktar. Türkçe klavyede Lift (;) ve Extract (') doğru mu? Yanlışsa
    Ayarlar > Genel'deki "Noktalama kısayollarını..." kutusunu kapatıp tekrar deneyin.
11. Fare tekerleği düzen değiştiriyor mu (alttaki noktalar)? Esc ve ortada bırakmak iptal ediyor mu?
12. Kısa sağ tık Premiere'de normal bağlam menüsünü açıyor mu?
13. İki monitörde ve %125/%150 ölçeklemede tekerlek imlecin tam altında mı, ekrandan taşmıyor mu?
14. Tepsiden **Duraklat** tekerleği kapatıyor, tekrar basınca açıyor mu?

**Panel ve köprü**
15. Panel kodla eşleşiyor mu? Premiere'i ve Orbit'i kapatıp açınca kod sormadan bağlanıyor mu?
16. Panel kapalıyken (sekme kapatılmış) **Panel** düzenindeki PiP dilimleri hâlâ çalışıyor mu?
17. Panel bağlı değilken bir panel dilimi seçince "Premiere paneli bağlı değil" uyarısı görünüyor mu?
18. **Ritim marker** dilimi seçili müzik klibine marker ekliyor mu, tek Ctrl+Z ile geri alınıyor mu?
    (Renkler ayrı bir geri alma adımıdır.)

**Efekt presetleri**
19. Ayarlar > Efekt presetleri listesi Premiere'deki presetlerinizi gösteriyor mu?
20. İşaretlenen presetler tekerlekte **Presetler** düzeninde çıkıyor ve seçili kliplere uygulanıyor mu?

**Ayar dosyası**
21. settings.json'da bir dilimin adını değiştirip kaydedince tekerlek yeniden başlatmadan güncelleniyor mu?
22. Dosyayı bozunca (ör. bir parantez silin) Orbit çökmeden uyarı gösteriyor ve dosyayı ezmiyor mu?

**Güncelleme ve kaldırma**
23. Orbit açıkken yeni bir kurulum çalıştırınca Orbit kapatılıp güncelleniyor ve yeniden açılıyor mu?
24. Kaldırma Orbit'i kapatıp siliyor, Run kaydını temizliyor mu?
