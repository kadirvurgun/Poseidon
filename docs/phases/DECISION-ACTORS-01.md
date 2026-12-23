# DECISION-ACTORS-01: kararı kim verebilir

Tarih: 2026-12-04. Dal: `feature/decision-actors` (`3909cc7d` üzerinden). Kaynak: dalga 3 bağımsız QA notları; 52.02 Rev3 paragraph:14, 136, 219-221, 343-345.
Yerel olarak doğrulanmış bir alt pakettir; tamamlanmış sprint veya yayın kapısı değildir.

## 1. Davet edilen kişi karar verebilir

**Karar:** daveti kabul edilmiş, tek ve aktif bir veritabanı üyeliği insan sayılır.

Kodun kanıtladığı:

| Soru | Yanıt |
|---|---|
| Daveti kim açar? | Yalnız `membership.manage` yetkisi ve kiracı geneli yönetimi olan yönetici. Kendinde olmayan yetkiyi veremez, kendi yetkisini değiştiremez. |
| Kabul ne ister? | Kimlik sağlayıcıda etkileşimli giriş (PKCE) ve tek kullanımlık, süreli, 256 bit belirteç. Hesaba issuer ve subject bir kez bağlanır; aynı kimlik ikinci bir hesaba bağlanamaz. |
| Servis hesabı bağlanabilir mi? | Veritabanı yalnız `AccountType = 'Human'` kabul eder. API'de yalnız çerezli oturum vardır. Depodaki UAT ve laboratuvar realm tanımlarında servis hesabı, doğrudan parola girişi ve kendi kendine kayıt kapalıdır. Kaynak da servis hesabına etkileşimli giriş vermez. |

Kalan risk: kimlik sağlayıcıyı yöneten kişi bir otomasyona normal kullanıcı hesabı açarsa sistem bunu ayırt edemez. Yapılandırmada `ActorKind = "Human"` yazmak da aynı güvene dayanır. Operatör, o kimlik için başka türde bir yapılandırma kaydı ekleyerek kararı kapatabilir.

**Kural** tek yerdedir: `HumanMembership` (`backend/Poseidon.Api/MembershipResolution.cs`). Önceki yedi kopya ona yönlendirildi. Kural eşzamanlıdır ve sorgu açmaz; istek başında okunan üyelik durumunu kullanır. Davet kabulü bu okumaya, yalnız veritabanı üyelikleri için, bir sorgu ekler.

Kapalı kalan durumlar: aynı kişi için iki tür üyelik, birden çok kayıt, askıda veya iptal edilmiş üyelik, kimlik çakışması, kabul edilmiş daveti olmayan hesap (USER-ADMIN-02 öncesi), AI, servis ve türü belirtilmemiş kayıtlar.

Görevlendirme isteyen kararlar (kalkış, römorkör, günlük rapor incelemesi, pilot kapısı, düzenleme incelemesi ve benzerleri) davet edilen kişiye kapalıdır. Görevlendirme yalnız operatör yapılandırmasındadır.

## 2. Risk modülü

Değerlendirme onayı ve iadesi, şablon yayımı ve iadesi ile yöntem yayımı tek bir insan üyeliği ister (403 `permission_denied`). Komutlar, ekran bayrakları ve emniyet iş listesi aynı denetimi kullanır. Ayrı bir "kullanımdan kaldır" komutu yoktur; eski şablon revizyonu yeni yayımla yürürlükten kalkar.

## 3. Sıfırlanan yazar listeleri

Üç kayıtta da yeni tur önceki metinden başlar. Bu nedenle sıfırlama doğru değildi.

| Kayıt | Açık | Çözüm |
|---|---|---|
| Risk şablonu | Düzenleme göndereni siliyordu; yeni revizyon yalnız onu açan kişiyle başlıyordu. | Gönderen yazar listesine yazılır. Yayımlayan, şablonun hiçbir revizyonunda yazar veya gönderen olamaz. |
| Servis raporu | Düzeltme (AMEND) listeyi sıfırlıyordu. | Liste korunur; yazarlar ayrıca değişmez revizyon geçmişinden okunur. |
| Römorkaj planı | Değişiklik (AMEND) listeyi sıfırlıyordu. | Aynı kural. |

`20261204101912_RiskTemplateSubmitters` migration'ı, silinmiş şablon gönderenlerini değişmez komut kayıtlarından (`RiskCommandReceipts`) yazar listesine ekler. Şema, içerik ve özet değeri değişmez. Servis raporu ve römorkaj planında eski kayıtlar için veri değişikliği gerekmez.

Karar veren kişi yazar sayılmaz; sonraki turda yeniden karar verebilir.

## Doğrulama

| Denetim | Sonuç |
|---|---|
| Release derleme | 0 hata |
| `has-pending-model-changes` | Değişiklik yok |
| Domain / Persistence / Api (Docker'sız) | 1842 / 217 / 593 geçti |
| `tsc`, yardım testleri | Geçti (5 dosya, 991 test) |
| PostgreSQL testleri ve migration'ın uygulanması | DEFERRED (CI) |

Veritabanısız testler: `DecisionActorPolicyTests`. PostgreSQL testleri: `RiskAssessmentApiTests` (2), `TechnicalRecordApiTests` (1), `TowageApiTests` (1), `UserAdministrationTests` (1).

## Açık kalanlar

- Sorumlu seçim listeleri (sertifika yenileme, sörvey hazırlığı, yönetim gözden geçirmesi katılımcıları) yalnız yapılandırmadaki kişileri gösterir (P5202-OPEN-01).
- Risk değerlendirmesinin katılımcı teyidi insan üyeliği denetlemez; yalnız katılımcı olarak yazılan hesap teyit verebilir.
- Servis raporu ve römorkaj kuralı API katmanındadır; veritabanı tetikleyicisi eklenmedi.
- 15 dildeki kılavuz çevirileri güncellenmedi; yalnız TR ve EN değişti.
