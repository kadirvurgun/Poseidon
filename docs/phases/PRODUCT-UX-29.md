# PRODUCT-UX-29 — RAD-008-S2 uzaktan operasyon: gecikmeli açılış, süre aşımı bildirimi, UXF-10 yükseltmesi

Durum: S2 CI_VALIDATED (CI 52692353016, 67cfeb2f, 8/8 yeşil; PG `RemoteOperationMonitorApiTests` dahil). QA düzeltmeleri (377899fb) yerelde doğrulandı, CI'ları sonraki koşuda. Canonical kabul değildir; pilot/uzman kapıları açık.
Kaynak: `docs/requirements/po-rad-20261210.md:16` (RAD-008), tasarım `docs/analysis/rad-008-remote-operations-20261230.md` §3 ("LINK_LOST > N dk", "Süre aşımında UXF-10 yükseltmesi"). S1: `docs/phases/PRODUCT-UX-28.md`. Canonical 121 iş / 970 SP sayımına girmez.
Commit'ler: 67cfeb2f (S2), QA düzeltmeleri bu raporla aynı commit'te.

## Teslim edilen davranış
- **Gecikmeli açılış.** Profile `OpenDelayMinutes` eklendi (0..1440, 0 = hemen). Yalnız LINK_LOST kuralıyla birlikte kullanılabilir ve diğer profil alanları gibi dört gözle onaylanır. Gecikme varsa alım LINK_LOST olayını yalnız kaydeder. İzleyici müdahaleyi şu koşullarla açar:
  - kaynağın saatine göre gecikme süresi dolmuş olmalı,
  - aynı kaynak o andan sonra LINK_RESTORED göndermemiş olmalı,
  - aynı kaynağın kaybı başka bir müdahaleyle "kapsanmamış" olmalı. Kapsanma: canlı bir müdahale var ya da kayıp alındıktan sonra açılmış/kapanmış bir müdahale var.

  Aynı kaynağın bekleyen kayıplarından yalnız en eskisi açılır. Kayıp hiçbir zaman sessizce düşmez; geri gelene ya da kapsanana kadar bekler. Ekranda "Açılış zamanı" rozeti ve bekleyen sayısı görünür.
- **İzleyici** (`RemoteOperationMonitor`, BackgroundService, `RemoteOperations:Monitor` ayarı, varsayılan 60 sn): yalnız profili ACTIVE olan gemilere bakar. Her adım ayrı bir audit'li SERIALIZABLE işlemdir. Tekil anahtarlar sayesinde yeniden başlatma, ikinci kopya ya da yarış zarar vermez.
- **Süre aşımı bildirimi.** DueAt'i geçen canlı müdahale, gemide işlem yapabilecek kişilere (`remoteops.write` + gemi düzenleme yetkisi) bir kez uygulama içi bildirim olarak gider (`INTERVENTION_OVERDUE`).
- **UXF-10 yükseltmesi.** Yükseltme kuralına yeni tür eklendi: `REMOTE_INTERVENTION`. `ANY` kuralları da bu türü kapsar. Üstlenilmemiş (OPEN) müdahale, açılıştan itibaren bekleme süresi dolunca kuralın hedef rolüne veya kişisine iletilir (`INTERVENTION_ESCALATED`). Üstlenme onay sayılır; CLAIMED durumdaki müdahale yükseltilmez. Müdahalenin kendi önem derecesi yoktur. Hiçbir kuralın atlanmaması için CRITICAL kabul edilir. Bu yalnız bildirimin kime gideceğini belirler, durumu sınıflandırmaz.
- **Kimse yoksa.** Bildirilecek kimse bulunamazsa müdahale üzerinde `NO_RECIPIENT` olarak görünür (uyarı rengiyle, asla yeşil değil). Biri ulaşılabilir olunca bildirim gönderilir. Bildirim müdahalenin hiçbir alanını değiştirmez. Okunduğunun kanıtı da değildir.
- **Kalıcılık.** `RemoteInterventionNotices` tablosu: (müdahale, tür) başına tek satır. Guard yalnız NO_RECIPIENT satırının yeniden işlenmesine izin verir. Audit yalnız kapalı kodlar ve sayı içerir. Migration `20261230055210_Rad008S2MonitorAndNotices`. Down eski CHECK'leri NOT VALID ekler, böylece yeni kodlu satırlar varken de geri alınabilir.
- **Gelen kutusu.** `REMOTE_INTERVENTION` türündeki bildirim, `remoteops.read` yetkisi yoksa maskelenir (gemi kapsamına ek olarak).
- **Web.**
  - Profil formunda gecikme alanı (LINK_LOST olmadan hata).
  - Olay ızgarasında açılış rozeti ve "Müdahale aç" (olaydan, `eventId` ile). Kaynak notu olan olaylarda (LINK_RESTORED / ALARM_CLEARED) bu düğme yoktur.
  - Müdahale sayfasında "Kimlere bildirildi" listesi.
  - Gelen kutusu ve yükseltme kuralı sözlükleri güncellendi. 17 dil.

## Varsayımlar (kullanıcı soru istemiyor; makul varsayım)
- Gecikme kaynağın saatine (SourceTime) göre sayılır. Bekleyen kayıp yalnız şu anki ACTIVE revizyon onaylandıktan sonra alınmışsa bu revizyonun kuralıyla açılır.
- Bildirim gelen kutusuna yazılır. Gelen kutusu onu web push olarak da sunar; kişi push'u kapatabilir, uygulama içi kayıt kalır. E-posta yoktur (S3'e aday).
- Müdahale başına tek yükseltme adımı yapılır (vadesi gelen en kısa kural). Birden çok kuraldan oluşan zincir izlenmez (S3'e aday).
- Açılan müdahalenin `OpenedBy` alanı olayı gönderen entegrasyon principal'idir. Audit aktörü `system:remote-operations` olur.

## Bağımsız QA (30.12.2026)
Blocker yok. İki major ve bazı minor bulgular düzeltildi:
- **M1:** bekleyen kayıp sorgusu, "geri geldi" ve "kapsandı" koşullarını üst sınırdan sonra bellekte uyguluyordu. Bu yüzden 200'den fazla geri gelmiş kayıp daha sonraki gerçek bir kaybı gizleyebiliyordu. Düzeltme: koşulların tamamı SQL'de, sınırdan önce uygulanıyor.
- **M2:** yeni bir profil revizyonu onaylanınca bekleyen kayıp düşüyordu. Düzeltme: başlangıç zamanı, LINK_LOST kuralının kesintisiz yürürlükte olduğu ilk onaydan alınıyor. Gecikmesiz yeni revizyon da eski bekleyen kayıpları açıyor.
- **m3:** bir kişinin açtığı müdahale yalnız kendi olayını kapsıyor.
- **m5:** paylaşılan test host'unda izleyici kapalı.
- **m6:** push davranışı rapora ve yoruma doğru yazıldı.
- **m8:** iki bildirimi de gönderilmiş müdahaleler SQL'de dışarıda bırakılıyor.
- **m4:** tek yükseltme adımı sınırı belgelendi.

Yeni PG vakası: `QA_S2_many_restored_losses_and_a_new_revision_never_hide_a_waiting_loss`.

Açık kalanlar: m7 (açılış işleminde okuma kapsamının daraltılması), nit #9/#11.

## Gerçek doğrulama (30.12.2026, yerel)
| Kontrol | Sonuç |
|---|---|
| Solution build (Release) | 0 hata / 0 uyarı |
| `has-pending-model-changes` | değişiklik yok |
| Domain tam | 3673/3673 |
| Persistence unit | 419/419 |
| API unit (Integration hariç) | 1020/1020 (QA düzeltmelerinden sonra da 1020/1020) |
| Script'ler (i18n_untranslated, s1_audit_contract, endpoint_profiles, pre_pilot_security_gate, regression_inventory) | 44/44 |
| vitest RemoteOperations + NoticeBell + NotificationEscalationRules + DueNotices | 49/49; i18n + menü + yardım 105/105 |
| tsc / eslint (değişen dosyalar) / i18n eksik anahtar | temiz / temiz / 0 |
| PG `RemoteOperationMonitorApiTests` + S1 `RemoteOperationApiTests` | yerelde DEFERRED (Docker kapalı); CI'da koşacak |

## Açık / sonraki
- S3 adayları:
  - e-posta/push kanalı ve kişi bazlı kapatma tercihi,
  - süre aşımı bildiriminin hedefinin müşteri ayarı olması,
  - entegrasyon için oturum+CSRF dışı servis taşıması (UXF-05).
- İnsan/uzman kararları açık (tasarım §5): MASS Code terimleri, açılış kuralları ve süreleri (DPA), alarm protokolü, saklama süresi.
