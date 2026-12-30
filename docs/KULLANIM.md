# LingoCue kullanım kılavuzu

*[English guide](USER-GUIDE.md)*

LingoCue bir videonun konuşmasını yazıya döker, yazıyı düzeltir, başka dillere çevirir ve
altyazıyı istediğiniz görünümle videoya gömer ya da ayrı dosya olarak verir.

- [Kurulum](#kurulum)
- [İlk açılış](#ilk-açılış)
- [Adım adım: videodan altyazıya](#adım-adım-videodan-altyazıya)
- [Altyazıyı düzenlemek](#altyazıyı-düzenlemek)
- [Üst çubuk](#üst-çubuk)
- [Ara ya da komut (Ctrl+K)](#ara-ya-da-komut-ctrlk)
- [Stil ve arka plan kutusu](#stil-ve-arka-plan-kutusu)
- [Dışa aktarma](#dışa-aktarma)
- [Yapay zekâ motorları ve maliyet](#yapay-zekâ-motorları-ve-maliyet)
- [Ayarlar](#ayarlar)
- [Güncellemeler](#güncellemeler)
- [Sorun giderme](#sorun-giderme)

## Kurulum

İndirmeler GitHub'daki [sürümler sayfasındadır](https://github.com/eneskaramanoglu/lingocue/releases/latest).

### Windows (64 bit)

1. `LingoCue-win-Setup.exe` dosyasını indirip çalıştırın. Yönetici izni istemez; uygulama
   kullanıcı klasörünüze (`%LocalAppData%\LingoCue`) kurulur. Masaüstüne ve Başlat menüsüne kısayol eklenir.
2. Windows "Windows bilgisayarınızı korudu" uyarısı gösterebilir. Uygulama ücretli bir kod imzalama
   sertifikasıyla imzalı olmadığı için bu uyarı normaldir: **Ek bilgi → Yine de çalıştır**.
3. Kurmadan denemek isterseniz `LingoCue-win-Portable.zip` dosyasını açıp `LingoCue.exe`'yi çalıştırabilirsiniz
   (bu sürüm kendini güncellemez, yeni sürümü haber verir).

Kaldırmak için: **Ayarlar → Uygulamalar → LingoCue → Kaldır**. Ayarlarınız ve indirdiğiniz modeller
(`%AppData%\LingoCue`) silinmez. Aynı klasördeki `recovery`, varsa kaydedilmemiş çalışmalarınızın kopyasını tutar; kopyalar
bilgisayarınızdan çıkmaz ve tanılama paketine girmez.

### macOS 15 ve üstü (Apple Silicon: M1, M2, M3, M4)

1. `LingoCue-<sürüm>-osx-arm64.dmg` dosyasını açın ve **LingoCue**'yu **Applications** klasörüne sürükleyin.
2. Uygulama Apple tarafından onaylanmış (notarize) değildir. İlk açılışta macOS "hasarlı" ya da
   "açılamıyor" diyebilir. Terminal'de bir kez şunu çalıştırın:

   ```sh
   xattr -dr com.apple.quarantine /Applications/LingoCue.app
   ```

3. Sonra LingoCue'yu normal şekilde açabilirsiniz.

### Başka bir şey kurmanız gerekmez

Ses ve video işleyen FFmpeg uygulamayla birlikte gelir. Bilgisayarınızda kurulu bir FFmpeg varsa ona dokunulmaz ve
kullanılmaz; böylece sonuç her bilgisayarda aynıdır. (1.6 ve önceki sürümlerde FFmpeg'i ayrıca kurmak gerekiyordu.)

### Uygulamanın dili

Uygulama Türkçe bir bilgisayarda Türkçe, diğerlerinde İngilizce açılır. Bunu **Ayarlar → Tercihler → Genel →
Uygulamanın dili (Language)** altından değiştirebilirsiniz. Uygulama yeniden başlatmayı önerir; önce kaydedilmemiş işinizi
sorar, sonra aynı dosyayla açılır. Bu ayar altyazılarınızın dilini değiştirmez.

## İlk açılış

Karşılama ekranının sağındaki **Hazırlık** listesi neyin hazır olduğunu gösterir:

| Satır | Anlamı |
| --- | --- |
| FFmpeg | Video açar ve dışa aktarır; uygulamayla gelir, "hazır" görünmelidir. |
| Gemini anahtarı | Bulutta düzeltme, çeviri ve Gemini ile transkripsiyon için. Yerel motor kullanacaksanız gerekmez. |
| Whisper modeli | Yerel transkripsiyon modeli; ilk transkripsiyonda bir kez iner (~1 GB). |
| Donanım | Ekran kartınız ve bellek; bu bilgisayar için önerilen ayarlar. |
| Yerel model (Ollama) | Bilgisayarınızda çalışan dil modeli (isteğe bağlı). |

**Önerilen ayarlar:** **Ayarlar → Tercihler → Genel → Önerilen ayarları uygula**, ekran kartınıza uygun
Whisper modelini ve doğruluk ayarını seçer.

**Gemini anahtarı:** [Google AI Studio](https://aistudio.google.com/apikey)'dan bir anahtar alın ve
**Tercihler → API anahtarları**'na yapıştırın. Anahtar Windows Kimlik Bilgisi Yöneticisi'nde ya da
macOS Anahtar Zinciri'nde saklanır; proje dosyalarına yazılmaz.

## Adım adım: videodan altyazıya

Üst çubuktaki üç adım işin sırasını gösterir: **Transkribe → Düzelt → Çevir**.

1. **Video ya da ses dosyası açın.** Dosyayı pencereye sürükleyin ya da **Video veya Ses Aç** (Ctrl+O). Sol
   tarafta oynatıcı ve zaman çizelgesi açılır. Ses dosyaları (WAV, MP3, M4A, FLAC…) siyah bir görüntü üzerinde
   oynatılır; altyazılar yine orada önizlenir. Ses dosyasından altyazı dosyası (SRT, VTT, ASS) dışa aktarılır.
2. **Transkribe (Ctrl+T).** Konuşmayı yazıya döker.
   - **Whisper (yerel):** ücretsizdir, video bilgisayardan çıkmaz. Ekran kartı varsa onu kullanır.
   - **Gemini Transcribe (bulut):** gürültülü ve çok konuşmacılı videolarda daha iyidir; dakikası yaklaşık 0,005 $.
   - Sonuçta **Kaynak** izi oluşur. Ses tanımanın emin olmadığı satırlar **!** ile işaretlenir; bunları dinleyip kontrol edin.
   - Böyle bir satırda emin olunmayan kelimeler zaman çizelgesinde turuncu çizgiyle gösterilir. Düzenleme kutusunun altındaki kelime düğmeleri, o kelimeyi biraz öncesinden çalar.
   - **Birden çok dil konuşulan videolar:** Konuşma dili olarak **Karışık (birden çok dil)** seçin ve videoda
     konuşulan dilleri işaretleyin (en çok 3, ör. Türkçe, İngilizce, Korece). Her konuşma bölümünün dili bu
     diller arasından algılanır ve kendi dilinde yazılır; satırlar TR, EN, KO gibi dil etiketi alır. İlk
     kullanımda küçük bir dil algılama modeli (60 MB) bir kez iner. Aynı cümlenin içindeki dil geçişleri
     ayrılmaz.
   - **Konuşmacıları ayır:** Birkaç kişinin konuştuğu videolarda (ör. masada sohbet) kutuyu işaretleyin. Whisper
     ile **Kişi sayısı**nı da seçin; doğru sayı sonucu belirgin iyileştirir. Kimin konuştuğu bilgisayarda
     bulunur (ilk kullanımda ~36 MB iner, 30 dakikalık video için yaklaşık 2 dakika ek iş, Whisper ile aynı
     anda çalışır). Satırlar kişi değişince bölünür ve **K1, K2…** etiketi alır. İki kişinin aynı anda
     konuştuğu satırlar **!** ile işaretlenir: orada ses tanıma sesi yüksek olanı yazar, ötekini atlayabilir.
     Çok kısa sözlerde (“Evet”, “Var var”) konuşmacı tahmini zayıftır; bunları kontrol edin.
3. **Düzelt.** Yapay zekâ yazım, noktalama ve özel isimleri düzeltir, satırları okunur uzunlukta tutar.
   Sonuç ayrı bir **Düzeltilmiş** izdir; orijinal korunur. Çok değişen satırlar **!** ile işaretlenir.
4. **Çevir.** Bir ya da birkaç hedef dil seçin (ör. İngilizce ve Korece). Her dil ayrı bir iz olur.
5. **Dışa aktar (Ctrl+E).** Altyazıyı videoya gömün ya da SRT/VTT/ASS dosyası olarak kaydedin.

İpuçları:

- **Sözlük:** Özel isimleri (kişi, yer, marka) projenin sözlüğüne ekleyin. Hem Whisper hem düzeltme
  bunları sözlükteki gibi yazar. Kilitli terimler hiç değiştirilmez.
- **Yarıda kalan iş:** iptal ederseniz, internet kesilirse ya da kota dolarsa biten bölüm kaybolmaz; aynı iş için iki kez
  ödeme yapmazsınız.
  - *Düzeltme ve çeviri:* biten satırlar yeni izde durur. Üstteki **Kalan … satırı tamamla** düğmesi ya da **Altyazı →
    Başarısız satırları yeniden dene** yalnızca kalanları gönderir. İzi hiç istemiyorsanız **Geri al**.
  - *Gemini ile transkripsiyon:* uzun kayıtlar en çok 25 dakikalık parçalar hâlinde gönderilir ve biten her parça projede
    saklanır. **Kalanını tamamla…** Transkribe penceresini açar; **Kaldığı yerden devam et** işaretliyken yalnızca kalan ses
    gönderilir. Aynı motoru, modeli ve dili seçin; başka bir ayar baştan başlar. Whisper bilgisayarınızda ve ücretsiz
    çalıştığı için her seferinde baştan başlar.
- Projeyi **Kaydet** (Ctrl+S) ile `.lingocue` dosyası olarak saklayın. Video dosyası projeye kopyalanmaz;
  yerini değiştirirseniz proje açılırken sorar.
- **Kaydetmeden kapanırsa:** elektrik kesilir ya da uygulama çökerse, bir sonraki açılışta LingoCue kaydedilmemiş
  çalışmanızı sorar. **Kurtar** çalışmayı açar, **Sonra** bir dahaki açılışa bırakır, **Sil…** kopyayı siler. Kendi dosyanız
  siz kaydedene kadar değişmez; kurtardıktan sonra kaydetmeyi unutmayın.

## Altyazıyı düzenlemek

- **Satırlar** sekmesinde bir satır seçin; alttaki kutuda metni, başlangıcı ve bitişi düzenleyin.
- **Zaman çizelgesinde** satır bloklarını sürükleyerek kaydırın, kenarlarından tutarak uzatın ya da kısaltın.
  Ses dalgası konuşmanın nerede başladığını gösterir.
- **Böl (Ctrl+B)** ve **Birleştir (Ctrl+M)**; **Bul ve değiştir (Ctrl+F)**; **Geri al (Ctrl+Z)**.
- **Kontrol** sekmesi okuma hızı, satır uzunluğu ve çakışma sorunlarını listeler; tıklayınca o satıra gider.
- **Karışık dilli izlerde** satırların yanında dil etiketi görünür ve listenin üstündeki kutuyla tek bir dili
  süzebilirsiniz. Düzenleme kutusunun altındaki **Dil** düğmeleri seçili satırın dilini değiştirir
  (Ctrl+Shift+L sıradaki dile geçer). Okuma hızı ve büyük harf her satırda o satırın diline göre uygulanır.
  Düzeltme her satırı kendi dilinde tutar; çeviri, zaten hedef dilde olan satırlara dokunmaz. Dışa aktarırken
  **Karışık dilli izi dile göre ayrı dosyalara böl** ile her dil ayrı bir dosya (ör. `film.en.srt`) olur.
- **Konuşmacılar:** Düzenleme kutusundaki **Konuşmacı** alanı seçili satırınkini değiştirir. **Adlandır…**
  tüm konuşmacıları bir listede gösterir: “Konuşmacı 1” yerine “Enes” yazıp **Uygula** derseniz bütün
  satırları değişir (tek adımda geri alınır). **Stil → Konuşmacı adını göster** açıkken konuşmacı değişen
  satırların başına ad yazılır (“Enes: Afiyet olsun.”); önizleme, gömme ve SRT/VTT hepsinde aynı görünür.
- Tüm kısayollar: **Yardım → Klavye kısayolları**.

Okuma kuralları (satır başına karakter, saniyedeki karakter) **Tercihler → Altyazı kuralları**'ndadır.
Korece için Netflix kuralları (satırda 16 karakter) otomatik uygulanır.

## Üst çubuk

Menü, iş adımları ve pencere düğmeleri tek çubuktadır. Çubuğun boş yerinden tutup pencereyi taşıyabilir, çift tıklayıp
büyütebilirsiniz. Pencere daralınca menü soldaki **☰** düğmesinin altına girer. Mac'te menü ekranın üstündeki sistem
çubuğundadır; Tercihler ve güncelleme denetimi **LingoCue** menüsündedir.

## Ara ya da komut (Ctrl+K)

**Ctrl+K** (Mac'te ⌘K) ya da üst çubuktaki **Ara ya da komut** her şeyi tek kutuda arar:

- **Komut:** "çevir", "dışa aktar", "tema koyu" yazıp Enter'a basın.
- **Stil ayarı:** "boyut" ya da "kontur" yazınca ilgili sekme açılır; değeri ok tuşlarıyla hemen değiştirebilirsiniz.
- **Altyazı satırı:** satırdan bir iki kelime yazın; seçince video o satıra gider.
- **İz ve son dosyalar:** adını yazmanız yeterlidir.

Türkçe harf ve büyük/küçük harf fark etmez ("cevir" de olur). Soluk görünen komutlar o anda kullanılamaz.

Bir iş bitince üstte bir çubuk çıkar: ne olduğunu söyler ve sıradaki adımı düğme olarak sunar. Düğmeler yalnızca ilgili
pencereyi ya da sekmeyi açar; **yeniden dene** ve **Kalan … satırı tamamla** düğmeleri ise o satırları yapay zekâya hemen gönderir.

## Stil ve arka plan kutusu

**Stil** sekmesi altyazının görünümünü değiştirir; önizleme anında güncellenir ve dışa aktarılan videoyla
birebir aynıdır.

- **Sekmeler:** Ayarlar altı sekmededir: **Şablon**, **Yazı** (font, boyut, renk, kontur, gölge), **Kutu**, **Konum**,
  **Efekt** (belirme, karaoke) ve **Diller** (iki dilli mod, dile göre altyazı).
- **Renkler:** Sık kullanılan renkler tek tıkla seçilir; yanındaki kutu her rengi seçtirir. Hazır renk saydamlığı değiştirmez.
- **Sürgüler:** Her sayı bir sürgüyle değişir; siz sürüklerken önizleme de değişir.
  - Sayının kendisini de sağa sola sürükleyebilirsiniz (**Shift** ile daha ince). Kesin bir değer için sayıya tıklayıp yazın.
  - Sürgü sık kullanılan aralığı gösterir; daha büyük değerleri yazarak girebilirsiniz.
  - Etikete çift tıklayınca varsayılan değer geri gelir. Bir sürükleme tek Ctrl+Z ile geri alınır.
- **Videonun üstünde taşıma:** Stil sekmesi açıkken altyazıyı videoda tutup taşıyın, köşesindeki kareden büyütün.
  - Ortaya ve güvenli alana yaklaşınca kendisi oturur; **Alt** tuşu basılıyken oturmaz.
  - Ok tuşları küçük adımlarla, **Shift + ok** büyük adımlarla taşır.
  - Çerçevenin görünmesi için o anda ekranda bir altyazı olmalıdır. Kendi konumu olan (içe aktarılmış ASS) satırlar taşınmaz.

- **Şablonlar:** Her şablon bir kart olarak görünür.
  - Kartın küçük resmi, seçili satırın videonuzdaki görünümüdür.
  - Karta tıklayınca şablon uygulanır; Ctrl+Z ile geri alırsınız. Projenin şu anki görünümüne uyan kart mavi çerçeveyle işaretlenir.
  - Kendi stilinizi **Şablon olarak kaydet** ile tüm projelerde kullanabilirsiniz.
- **Yazı:** font, boyut, kalın/italik, harf aralığı, BÜYÜK HARF (Türkçe kurallarıyla i → İ).
  Bilgisayarda olmayan ya da Türkçe/Korece harfi eksik fontlar için uyarı çıkar; **Font dosyası ekle**
  fontu projenin `fonts` klasörüne kopyalar.
- **Arka plan kutusu:**
  - **Blok kutusu:** tüm satırların arkasında tek dikdörtgen; yazının konturu kalır.
  - **Satır kutusu:** her satırın arkasında ayrı kutu.
  - **Tam genişlik şerit:** videonun bir ucundan öbür ucuna bant.
  - Kutu rengi, **opaklık**, yatay/dikey iç boşluk, çerçeve kalınlığı ve rengi.
  - **Köşe yuvarlaklığı** (blok kutusu): yazının genişliği font dosyasından ölçülerek yuvarlak köşeli kutu çizilir. Ölçülemeyen ya da otomatik kaydırılacak kadar uzun satırlarda köşeli kutu kullanılır.
- **Konum:** dokuz hizalama ve kenar boşlukları. **Güvenli alan** kılavuzları önizlemede gösterilir.
- **Karaoke:** kelimeler konuşuldukça renklenir (Shorts tarzı). Kelime zamanı olan izlerde çalışır.
- **İki dilli mod:** ikinci bir izi (ör. İngilizce çeviri) ana altyazının altında gösterir.
- **Dile göre altyazı:** karışık dilli videolarda her konuşma dili için **Üstte** ve **Altta** ne gösterileceğini
  seçin: Gösterme / Orijinal / bir dile çeviri. Örnek:

  | Konuşulan | Üstte | Altta |
  |---|---|---|
  | Türkçe | Gösterme | Yok |
  | İngilizce | Türkçe çeviri | Yok |
  | Korece | Türkçe çeviri | İngilizce çeviri |

  Alt satır, iki dilli moddaki ikinci stili kullanır. Planın ihtiyaç duyduğu bir çeviri yoksa kartta
  yazar. **Eksik çevirileri yap** yalnızca o satırları yapay zekâya gönderir. Plan; önizlemede, videoya
  gömmede, altyazı katmanında ve dosyalarda uygulanır. SRT'de iki satır tek altyazıda alt alta yazılır.

## Dışa aktarma

**Dışa aktar** (Ctrl+E):

- **Videoya göm (burn-in):** Altyazı görüntünün parçası olur; her oynatıcıda aynı görünür.
  Kodlayıcı olarak ekran kartı (NVIDIA, AMD, Intel ya da Apple) seçilirse çok daha hızlıdır.
- **Ayrı altyazı izi (MKV/MP4):** Video yeniden kodlanmaz; altyazı açılıp kapatılabilir.
  MKV stilleri korur, MP4 yalnızca düz metni.
- **Yalnızca altyazı dosyası:** SRT (en yaygın), WebVTT (web) ya da ASS (stil, karaoke ve kutular dahil).
- **Altyazı katmanı (Premiere Pro / DaVinci Resolve):** Yalnızca altyazılardan oluşan, arka planı saydam
  bir MOV. Videoyla aynı boyutta, kare hızında ve uzunlukta. Ayrıntılar aşağıda.

Videoya gömerken **Biçim** seçilebilir:

| Biçim | Ne için | Not |
|---|---|---|
| H.264 · MP4 | Paylaşım (YouTube, sosyal medya) | 8 bit, her yerde açılır |
| HEVC 10 bit · MP4 | 4K ve 10 bit kaynaklarda yüksek kalite | Ekran kartı destekliyorsa hızlı, yoksa işlemciyle (x265) yavaş |
| ProRes 422 HQ · MOV | Kurgu için ana kopya | 4K'da dakikası ~2,6 GB |

Videoya gömmek her zaman görüntüyü yeniden kodlar. Hiç kayıp istemiyorsanız altyazı katmanını kullanın.

### Premiere Pro iş akışı (4K, uzun videolar)

1. Videonuzu Premiere'den dışa aktarın (ya da LingoCue'da kaynak dosyayla çalışın) ve LingoCue'da altyazıyı hazırlayın.
2. **Dışa aktar → Altyazı katmanı**, kodek **QuickTime Animation**. 40 dakikalık 4K bir videoda üretim
   yaklaşık 13–15 dakika sürer ve dosya ~160 MB tutar. Stilde yumuşak geçiş (fade) varsa ve katmana dahil
   edilirse dosya yaklaşık 10 kat büyür (~1,7 GB). Geçişi Premiere'de de ekleyebilirsiniz.
3. Premiere'de MOV'u içe aktarın ve videonun üstündeki **V2** izine, 00:00'a koyun.
4. Premiere'in kendi dışa aktarımını yapın. Görüntü yalnızca bir kez kodlanır; 10 bit ve HDR korunur.
5. Altyazıyı düzeltirseniz yalnızca katmanı yeniden üretip V2'deki dosyayı değiştirin.

Premiere'in SRT ile çalışmasını tercih ederseniz SRT dışa aktarın. Ancak kutular, iki dilli düzen ve
renkler Premiere'de yeniden ayarlanmalıdır.

Dışa aktarma işleri arka planda sürer; ilerlemeyi sağ alttaki **İşler**'den izleyebilirsiniz.

> Arka plan kutuları ve şerit libass ile çizilir. Videoya gömüldüğünde her yerde aynı görünür;
> ayrı ASS dosyası olarak verildiğinde libass kullanmayan oynatıcılar onları farklı gösterebilir.

## Yapay zekâ motorları ve maliyet

| | Ne için | Maliyet | Gizlilik |
| --- | --- | --- | --- |
| Whisper (yerel) | Transkripsiyon | Ücretsiz | Video bilgisayardan çıkmaz |
| Gemini Transcribe | Transkripsiyon | ~0,005 $/dk | Ses Google'a gönderilir |
| Gemini (Flash/Pro) | Düzeltme, çeviri | Kısa bir video için genelde 1 sentin altında | Metin Google'a gönderilir |
| Ollama (yerel) | Düzeltme, çeviri | Ücretsiz | Metin bilgisayardan çıkmaz |

- Her işlemden önce tahmini maliyet gösterilir.
- **Ücretsiz Gemini anahtarı** kullanıyorsanız **Tercihler → Dil modeli → Ücretsiz katman**'ı açın.
  İstekler sınıra göre aralıklı gönderilir ve zaman aşımı yaşanmaz. Ücretsiz katmanda Google gönderilen
  içeriği ürünlerini geliştirmek için kullanabilir; gizli videolar için ücretli anahtar kullanın.
- **Yerel model (Ollama):** [ollama.com](https://ollama.com)'dan kurun (Windows: `winget install Ollama.Ollama`,
  macOS: `brew install ollama`), bir model indirin ve **Tercihler → Dil modeli**'nde seçin.
  Hangi boyutun ekran kartınıza sığdığını **Tercihler → Genel → Bu bilgisayar** söyler:
  4 GB kartta ~4B, 8 GB'ta ~8B, 12 GB'ta ~12B, 16 GB ve üstünde ~20B ve üzeri modeller.

## Ayarlar

**Tercihler** (dişli simgesi):

- **Genel:** uygulamanın dili, transkripsiyon motoru, Whisper modeli, konuşma dili, **Whisper doğruluğu**
  (Otomatik / En iyi / Hızlı), sözlük ipuçları, güncelleme denetimi.
  - *En iyi* (beam search) daha isabetlidir ama yaklaşık iki kat yavaştır; *Otomatik* ekran kartı varsa açar.
  - *large-v3 (tam)* modeli 6 GB ve üstü ekran kartları içindir (3,1 GB indirme).
  - **Neural Engine hızlandırması** (yalnızca Apple Silicon): Whisper'ın bir bölümü Neural Engine'de çalışır. İlk kullanımda ~1,2 GB indirilir; ilk çalıştırma birkaç dakika sürebilir.
- **Dil modeli:** varsayılan motor (Gemini ya da Ollama), modeller, ücretsiz katman, paket boyutu.
- **Altyazı kuralları:** satır uzunluğu, satır sayısı, süreler, okuma hızı.
- **API anahtarları:** Gemini anahtarı.

## Güncellemeler

- LingoCue açılışta, günde en fazla bir kez yeni sürüm olup olmadığına bakar. GitHub'a yalnızca
  en son sürümün numarası sorulur; videolarınız, projeleriniz ya da anahtarlarınız gönderilmez.
  Kapatmak için: **Tercihler → Genel → Güncellemeler**.
- **Windows (Setup.exe ile kurulu):** güncelleme arka planda iner; üstteki şeritte
  **Yeniden başlat ve güncelle**'ye basın. Kaydedilmemiş işiniz varsa önce sorulur.
- **macOS ve taşınabilir zip:** şerit yeni sürümü haber verir; **Sürüm sayfasını aç** ile yeni `.dmg`'yi
  indirip eskisinin üzerine kurun.
- Elle denetlemek için: **Yardım → Güncellemeleri denetle**.

## Sorun giderme

| Belirti | Çözüm |
| --- | --- |
| "FFmpeg bulunamadı" | Uygulamanın bir dosyası eksik (bazen bir virüs programı siler). LingoCue'yu yeniden kurun; ayarlarınız ve projeleriniz silinmez. |
| "Kurtarma kopyası yazılamadı" | Disk dolu olabilir. Projenizi kaydedin ve yer açın; LingoCue kopyayı kendiliğinden yeniden dener. |
| Transkripsiyon çok yavaş | Durum çubuğu kullanılan cihazı gösterir. "CPU" yazıyorsa *large-v3-turbo* modelini seçin. NVIDIA kartlarda CUDA Toolkit 13 kurmak hızlandırır. |
| "Model yüklenemedi" | Ekran kartı belleği yetmiyor olabilir: daha küçük modeli seçin, sürücüyü güncelleyin. |
| Sessiz bölümlerde uydurma yazı | Bu satırlar **!** ile işaretlenir; silin ya da düzeltin. |
| Gemini "429" ya da zaman aşımı | **Ücretsiz katman** ayarını açın; yarıda kalan satırlar için **Başarısız satırları yeniden dene**, yarıda kalan transkripsiyon için **Kaldığı yerden devam et**. |
| Ollama'ya bağlanılamıyor | Ollama'nın çalıştığından emin olun (`ollama serve`) ve **Tercihler → Dil modeli → Bağlan ve listele**. |
| Korece harfler kutu (□) görünüyor | Stil sekmesindeki uyarıdaki Korece fontu seçin ya da Noto Sans KR'yi projeye ekleyin. |
| macOS "uygulama hasarlı" diyor | Kurulumdaki `xattr` komutunu çalıştırın. |

**Hata bildirmek:** **Yardım → Tanılama paketi oluştur** masaüstüne bir zip kaydeder (özet, son log'lar,
ayarlar; ev klasörü yolu gizlenir, anahtarlar yoktur). Sonra **Yardım → Hata bildir** ile GitHub'da yeni bir
kayıt açın, ne yaptığınızı yazın ve zip'i ekleyin. Log'lar: Windows `%AppData%\LingoCue\logs`,
macOS `~/Library/Logs/LingoCue`.
