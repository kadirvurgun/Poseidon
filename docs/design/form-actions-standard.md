# Form eylem çubuğu ve kayıt listesi standardı (PO6-D, 23.12.2026)

Kaynak: PO UAT tasarım ve akış denetimi, 23.12.2026 (`test-po/6/POSEIDON UAT tasarım ve akış denetimi.pdf`), "Düğme düzeni bozuk formlar", "Grid olmayan sayfalar", "Grid olup eksik olanlar" bölümleri.

## 1. Form alt çubuğu

- Tek bileşen: `FormActionBar` (`frontend/src/components/patterns/RecordForm.tsx`). Doğrudan `RecordFormActions` kullanan eski ekranlar da aynı kurala uyar.
- Yer: formun en altında, **sağ altta**; form pencereden uzunsa çubuk pencerenin altına **sabit** kalır (`sticky`, varsayılan açık). Çubuk formun doğrudan çocuğudur; araya sarmalayıcı öğe konmaz (sabitleme bozulur).
- Sıra: **Vazgeç · Taslağı kaydet · Kaydet**. Taslak tutmayan formda **Vazgeç · Kaydet**. Düğmeler birbirine bitişik durur, sol kenara veya ortaya dağılmaz.
- Birincil eylemin adı her yerde **Kaydet**. "Günlük kayıt oluştur", "Raporu kaydet", "Yetkiyi kaydet", "Markayı kaydet", "Üyelik oluştur" gibi adlar kullanılmaz; kaydın ayrıca ne yaptığı (ör. "kaydedince onaya gider") çubuğun notunda veya form açıklamasında yazılır.
- Bir formda tek kaydet çubuğu vardır. Aynı kaydın iki bölümü (ör. gemi düzenleme: genel bilgiler ve tescil bilgileri) tek **Kaydet** ile birlikte kaydedilir.
- Vazgeç her düzenleme/yeni kayıt formunda bulunur; kaydedilmemiş değişikliği atar ve listeye ya da kaydın görünümüne döner.
- Zorunlu alan eksikken Kaydet açık kalır; basılınca hiçbir şey gönderilmez, çubuk eksik alan sayısını söyler ve ilk alana götürür (`useFormAttempt`, POL-DEFAULT-01). Taslak eksik alanla kaydedilebilir.
- İş akışı adımları (Onaya gönder, Onayla, Reddet, Kapat) kaydet çubuğunun parçası değildir; kaydın adım panelinde durur.

## 2. Silme ve geri dönme

- Kalıcı silme yoksa eylemin adı **Pasife al** (geri alınabilir: **Etkinleştir**). "Kullanımdan kaldır", "Sil" (kalıcı silme olmayan yerde) kullanılmaz.
- **Sil** yalnız hiç kullanılmamış kaydın kalıcı silinmesidir; onay ister.
- **Kaydı iptal et** ve **Geri çek** yalnız iş akışı anlamı olan kayıtlarda (gönderilmiş başvuru, emir, talep) kullanılır.
- Listeye geri bağlantısı her yerde **Listeye dön** (`address.backToList`). "Kayıtlara dön", "Günlük kayıtlara dön", "Beyanlara dön" kullanılmaz.

## 3. Uzun formlar

- Tek sütunda uzayan formlar başlıklı bölümlere ayrılır (`RecordFormSection columns`); geniş ekranda alanlar iki sütunda durur (`form-grid`), dar ekranda tek sütuna iner.
- Eksik alanlar her alanın yanında ayrı liste olarak değil, formun üstünde tek özet (`FormErrorSummary`) ve alanın kendi hata metniyle gösterilir.

## 4. Kayıt listeleri

- Kayıt listesi olan her sayfa ortak grid'i kullanır (`EntityGrid` / `ListGrid`): arama, sütun başlığından sıralama, sütun filtresi ve **Filtre** düğmesi, sayfalama, satır seçimi, satır menüsü, CSV dışa aktarma.
- Panolarda (özet kartlar, sayaçlar) kart düzeni kalabilir; panonun içindeki kayıt listesi (gemiler, iş kuyruğu) grid'dir.
- UNKNOWN / veri yok durumu grid'de de olumlu (yeşil) görünmez.
