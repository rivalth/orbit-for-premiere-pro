# Ritme göre otomatik marker

Timeline'daki müzik klibini seçip tek tıkla her vuruşa, ölçü başına ya da her darbeye (transient)
marker koyar. Tüm ayarlar (sıklık, kaydırma, hassasiyet, BPM, aralık, renk, isim) anında önizlenir;
marker'lar **tek Ctrl+Z** ile geri alınır.

## Nasıl çalışır

```
Premiere (UXP paneli)                      Yardımcı uygulama (C# / .NET)
─────────────────────                      ─────────────────────────────
Seçili klip → dosya yolu, başlangıç,  ──►  beats.plan
in/out, hız                                 1. Ses çözme: WAV, MP3 (NLayer), Windows'ta Media Foundation
                                               (m4a, aac, mp4, mov, wma...), Mac'te afconvert, yoksa ffmpeg
                                            2. Analiz (önbellekli): onset zarfı → tempo → vuruşlar →
                                               ölçü başları → transient'ler
                                            3. Planlama: ayarlara göre marker listesi, medya zamanı →
                                               timeline zamanı (hız, ters oynatma, in/out dahil)
Marker'ları tek işlemde ekler        ◄──   [{ t, name, comment, color, kind }]
```

Analiz kodu `src/Orbit.Beats` içinde, tamamen C#; yerel (native) kütüphane yok.

| Adım | Yöntem |
| --- | --- |
| Onset zarfı | 22 050 Hz'e indirgeme, 1024 örnek pencere / 128 örnek adım (≈5,8 ms), log genlik, SuperFlux tarzı spektral akı (frekansta maksimum filtresi), 6 frekans bandında ayrı normalizasyon |
| Tempo | Onset zarfının otokorelasyonu + 2× harmonik, tercih edilen tempo etrafında log-normal ağırlık; en iyi 4 aday döner |
| Vuruşlar | Dinamik programlama ile vuruş takibi (Ellis 2007); "ritme bağlılık" ayarı = tightness |
| Eşit ızgara | İsteğe bağlı: bulunan vuruşlara en küçük kareler ile kusursuz sabit tempolu ızgara oturtulur |
| Ölçü başı | Her vuruş grubundaki bas (kick) darbesi ve armonik değişim puanlanır, en güçlü faz "1" seçilir |
| Transient | Uyarlamalı tepe bulma; güç 0–1 arası (hassasiyet ayarı bunu süzer) |

Doğruluk (otomatik testler, sentetik davul + akor kaydı): 75–160 BPM arası tempo ±%1, vuruş isabeti
F ≥ 0,97, ortalama sapma ±8 ms içinde; gürültü, %4 tempo kayması ve swing ile F ≥ 0,95; 4/4 ve 3/4
ölçü başı F ≥ 0,95. Gerçek şarkılarda librosa ile karşılaştırıldı: pop/rock/elektronikte neredeyse
birebir, swing'li canlı kayıtlarda bazı bölümlerde ayrışıyor (aşağıdaki "Sınırlar").
3 dakikalık bir şarkının analizi ≈0,5–1 sn, MP3 çözme ≈1 sn.

## Paneldeki ayarlar

**Marker** (analizi tekrarlamaz, anında önizlenir)

| Ayar | Ne yapar |
| --- | --- |
| Neye göre | Her vuruş / ölçü başları / transient (her darbe, tempodan bağımsız) |
| Sıklık | Her N. noktayı tut; "başlangıç" hangisinden başlanacağı (ör. N=2, başlangıç=1 → 2. ve 4. vuruşlar) |
| Ara vuruş | Vuruş veya ölçüyü 2, 3 ya da 4 eşit parçaya böler (sekizlik, triole, onaltılık) |
| Kaydırma | Tüm marker'ları ms cinsinden öne/arkaya alır (kesmeyi vuruştan hemen önce yapmak için eksi değer) |
| Zayıf vuruşları atla | Gücü bu yüzdenin altındaki vuruşları atlar (sessiz bölümler, girişler) |
| Hassasiyet | Yalnız transient modunda: yükseldikçe daha sessiz darbeler de bulunur |
| En az aralık | İki marker arasında en az bu kadar ms bırakır |
| Nereye | Klibin tamamı / sekans In-Out arası / playhead'den sonrası |
| Marker türü | Sekans marker'ı veya klip (kaynak) marker'ı; klip marker'ı müzik klibiyle birlikte taşınır |
| Eski marker'ları sil | Eklemeden önce aynı yerdeki eski Orbit ritim marker'larını kaldırır (aynı geri alma adımında) |
| İsim | `{n}` sıra no, `{bar}` ölçü, `{beat}` vuruş, `{bpm}`, `{time}`; varsayılan `{bar}.{beat}` → "12.3" |
| Renk | Normal marker rengi ve ölçü başı rengi |

**Analiz ayarları** (değişince şarkı yeniden analiz edilir, yine birkaç saniye)

| Ayar | Ne yapar |
| --- | --- |
| Tempo | Otomatik veya sabit BPM. Özetin altındaki alternatif tempo düğmeleri (ör. ½× / 2×) tek tıkla sabit BPM'e geçer |
| Arama aralığı | Otomatik tempo aramasının alt/üst sınırı (varsayılan 60–200) |
| Odak | Tüm frekanslar / bas-kick / trampet-hi-hat |
| Ölçü | Ölçüdeki vuruş sayısı; "1"i kaydır düğmeleri yanlış bulunan ölçü başını düzeltir |
| Ritme bağlılık | Düşük: müziğin küçük kaymalarını takip eder; yüksek: daha düzenli ızgara |
| Kusursuz eşit ızgara | Elektronik ya da klik ile kaydedilmiş müzik için tamamen sabit aralıklı vuruşlar |

Ön ayarlar panelde (UXP `localStorage`) saklanır; son kullanılan ayarlar da hatırlanır.
Her marker'ın açıklaması `orbit:beat` ile başlar: "Orbit marker'larını sil" yalnız bunları siler.

## Mac'te deneme (Premiere gerekmez)

Analiz motoru ve komut satırı aracı Mac'te birebir çalışır (.NET 10 SDK yeterli):

```bash
dotnet run --project src/Orbit.Beats.Cli -c Release -- ~/Music/sarki.mp3
dotnet run --project src/Orbit.Beats.Cli -c Release -- ~/Music/sarki.m4a --mode bars --click ~/Desktop/kontrol.wav
dotnet run --project src/Orbit.Beats.Cli -c Release -- sarki.wav --every 2 --offset -40 --format csv > marker.csv
dotnet run --project src/Orbit.Beats.Cli -c Release -- --help      # tüm ayarlar
```

`--click` şarkının üzerine her marker'da tık sesi ekleyip WAV yazar (ölçü başı tiz, ara vuruş pes):
dinleyerek zamanlamayı kulakla kontrol etmenin en hızlı yolu. Mac'te m4a/aac/mp4 dosyaları sistemle
gelen `afconvert` ile çözülür; ayrıca bir şey kurmak gerekmez.

Testler: `dotnet test --project tests/Orbit.Beats.Tests`

Panelin kendisi de Mac'te Premiere ile denenebilir: köprüyü (`dotnet run --project spikes/Orbit.Spikes.Bridge`)
çalıştırıp eklentiyi UXP Developer Tool ile yükleyin. Windows test adımları `spikes/README.md` içinde.

## Sınırlar ve sonraki adımlar

- **Tempo değişen şarkılar:** Vuruş takibi tek bir ana tempo kullanır; küçük kaymaları izler, ama şarkı
  ortasında belirgin tempo değişimi olursa o bölümde vuruşlar kayabilir. Çözüm planı: Beat This!
  (MIT) modelini ONNX ile yardımcıya eklemek (ikinci motor, aynı `beats.plan` arayüzü).
- **Swing / canlı kayıt:** Ölçü başı tahmini ve bazı bölümlerde vuruş fazı zayıflayabilir; "1"i kaydır,
  ritme bağlılık ve odak ayarları elle düzeltme içindir.
- **Time remapping** (hız eğrisi) uygulanmış klipler desteklenmiyor; sabit hız ve ters oynatma destekleniyor.
- **İç içe sekans** ya da dosyaya bağlı olmayan klipler analiz edilemez (dosya yolu yok).
- Marker renkleri, marker eklendikten sonra ayrı bir işlemle verilir: geri almada renkler ayrı bir adımdır.
- GPL/AGPL kütüphaneler (aubio, Essentia) kullanılmaz. Bağımlılıklar: NLayer (MIT), NAudio (MIT).
