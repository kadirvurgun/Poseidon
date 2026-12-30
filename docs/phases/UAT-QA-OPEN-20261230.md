# UAT-QA-OPEN-20261230 — 28.12.2026 UAT denetiminin açık kalan 10 maddesi

Kaynak: `POSEIDON_UAT_denetim_raporu.md` (28.12.2026) ve `docs/phases/UAT-QA-20261229.md` "Açık kalanlar". Dal `fix/uat-qa-open-20261230`, taban `origin/main@5f163580`. PO talimatı: "10 maddeyi de tamamla, eksik ekran kalmasın, UAT'ye al".

Bu bir UAT düzeltme paketidir; sürüm veya canonical sprint kabulü değildir.

## Teslim edilen davranış

| Madde | Davranış |
|---|---|
| QA-007 | Raporun 48 ekranında Yeni formu doğrudan açar; ilk alan aranabilir Gemi seçicisi (üst bardaki gemi varsayılan, yeni kayıtta değiştirilebilir). Gemi değişince form o geminin yetki ve listeleriyle yeniden açılır; yazılmış değerler sormadan atılmaz. Açık sinyal: Yeni'nin açtığı adres veya ekranın `newRecord`/`NewRecordScope` işareti; mevcut kayıt hiçbir zaman düzenlenebilir gemi alanı göstermez. RecordForm ürün koduna bağımlı değil (`record-form-lead.tsx` yuvası). |
| QA-009 | Raporun 34 genel bakış ekranı üst bardaki gemiyle açılır; gemi yoksa `FleetSummary` (gemi başına satır, durum "Bilinmiyor", asla hazır/yeşil değil; satır o geminin sayfasını açar). Gemi gerektiren rol ana sayfaları da aynı. |
| QA-023 | Yük kaydı, öğle/güverte/makine raporu ve belge türü kataloğunda ret alan bazında (`validation_failed` + `errors{field}`), formda işaretli; belge türünde tekrar eden kod (409) kod alanını işaretler. |
| QA-031 | TR kataloğundaki 428 çekince ifadesi sınıflandırıldı (`.runtime/qa031-sweep.md`, yerel); ~95 anahtar ekran başına tek kapalı "Hakkında" notuna taşındı; boş durumlarda ilk cümle görünür, açıklama notta (EntityGrid merkezi). Karar anındaki metinler (onay/GO/imza yanında, onay diyalogları, AI etiketi) ve gerçek uyarılar (hata, çevrimdışı, eski veri, yapılandırılmamış, gizlenmiş veri) yerinde kaldı. |
| QA-032 | Menü rozeti yalnız açtığı listenin gösterdiğini sayar; kısmi/okunamayan sayı "?" (asla 0). Gelen kutum tek liste (iş, gemi, son tarih, sorumlu). |
| QA-039 | Kayıt/form sayfalarında solda tek "← Geri" bağlantısı (erişilebilir ad "Listeye geri dön"); sağdaki "Listeye dön" düğmeleri kaldırıldı. |
| QA-048 | Rol başına tek ana sayfa (`role-home.ts`); pano sekmeleri ve "Diğer panolar" kaldırıldı; 16 eski pano adresi ana sayfaya yönlenir. |
| QA-055 | Sertifika ve faturada Dosyalar bölümü (`assurance.RecordFiles`, migration `20261230080806_UatRecordFiles`): yükle (tarama), listele, aç/indir, sürümle geri çek; desteklenmeyen tür açık mesaj. Sertifika dosyaları ayrıca `file.read`/`file.write` ister. |
| QA-062 | İşlem geçmişinde kişi filtresi (`/api/v1/audit/people`); gizli emniyet bildirimi ve anonim öneri satırları kişiyle bulunamaz; sunucu tarafı sıralama (zaman/kişi grubu/işlem/nesne) ve sayfalama (en fazla 10000 ofset). |
| Yetki matrisi | 1323/1024 px'te yatay taşma yok; gizli modüllerde "Yok" dışı seviye varsa grid yanında yazılır. |

## Doğrulama (gerçek sonuçlar, yerel)

| Kontrol | Sonuç |
|---|---|
| `dotnet build Poseidon.slnx -c Release` | 0 uyarı, 0 hata |
| Domain testleri | 3529/3529 |
| Persistence birim (Integration hariç) | 415/415 |
| `api_test_gate.py --scope unit` | PASS 1028/1028 |
| Python `unittest discover scripts` | 861 test OK (16 skip) |
| EF bekleyen model değişikliği | yok |
| `tsc -b` / `eslint . --max-warnings 0` | exit 0 / exit 0 |
| vitest tam paket | 6167/6167, 436 dosya |
| Playwright (yerel, desktop chromium) | 197 geçti; 2 gerçek hata düzeltildi (Bugün kısmi görünüm uyarısı tam görünür, filo özetinde uzun gemi adı taşması); kalan 3 product.spec yerelde DB olmadığından 503 (ortam), CI'da |
| PG entegrasyon testleri (RecordFileApiTests, audit kişi filtresi/sıralama) | DEFERRED → CI |
| Bağımsız QA | ACCEPT_WITH_FIXES: 1 MAJOR (sertifika dosyalarında file.read/write) + 7 MINOR düzeltildi; 2 MINOR bilinçli bırakıldı (gelen kutusu "?" temkinli; yeni form işaretleme sağlamlaştırması) |

## Bilinen sınırlar
- Yeni formu menü bağlantısından/doğrudan adresten açınca gemi alanı yok (İş talebi, Dijital altyapı kendi seçicisini kullanır).
- Filo özetinde gemi başına gerçek sayı yok (ekranların filo verisi yok); durum "Bilinmiyor".
- İşlem geçmişinde "kişiye göre" sıralama ada göre değil gruplamadır (gizlilik).
- Sunucu menü rozet uç noktası artık kullanılmayan karar/emniyet/iş akışı sayılarını hâlâ üretir (arayüz yok sayar).
