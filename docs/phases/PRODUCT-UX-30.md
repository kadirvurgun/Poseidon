# PRODUCT-UX-30 — RAD-008-S3 uzaktan operasyon: yükseltme zinciri ve süre aşımı bildirim hedefi (müşteri ayarı)

Durum: S3 CI_VALIDATED (CI 52738075224, ac8175cf, 8/8 yeşil; PG `S3_each_due_rule_...` dahil). QA düzeltmeleri (b89cd8f3) yerelde doğrulandı; CI'ları sonraki koşuda. Canonical kabul değildir; pilot/uzman kapıları açık.
Kaynak: `docs/requirements/po-rad-20261210.md:16` (RAD-008), tasarım `docs/analysis/rad-008-remote-operations-20261230.md` §3 ("Süre aşımında UXF-10 yükseltmesi"), §5.2 (açılış/süre kuralları müşteri ayarı). S2: `docs/phases/PRODUCT-UX-29.md` (S3 adayları). Canonical 121 iş / 970 SP sayımına girmez.

## Teslim edilen davranış
- **Yükseltme zinciri.** S2'de müdahale başına tek yükseltme adımı vardı. Artık bekleme süresi dolan her yürürlükteki şirket kuralı (`REMOTE_INTERVENTION` veya `ANY`) ayrı bir adım (`NotificationEscalationRulePolicy.DueInterventionSteps`; kısa bekleme önce, sonra ad, sonra id).
  - Her adım kendi hedefine bir kez gider. Hedefi erişilemeyen adım atlanmaz, `NO_RECIPIENT` olarak görünür; sonraki adımlar yine gider.
  - Üstlenme (CLAIMED) zinciri bitirir.
  - İki adımın da adını taşıdığı kişi gelen kutusunda tek kayıt görür.
  - Kalıcılık: müdahale başına tek OVERDUE satırı (`IX_RemoteInterventionNotices_OneOverdue`), müdahale ve kural başına tek ESCALATION satırı (`IX_RemoteInterventionNotices_OneStep`). Guard: bir adımın kuralı ve hedef türü hiç değişmez.
- **Süre aşımı bildirim hedefi (müşteri ayarı).** Profile `OverdueTargetRoleId` eklendi.
  - Boş = gemide işlem yapabilecek kişiler (S2 davranışı).
  - Dolu = sabit rol paketi veya yayımlanmış, emekli olmamış operatör rolü. Taslakta, onayda ve her bildirimde yeniden kontrol edilir. Dört gözle onaylanır.
  - O rolü taşıyan ve gemiyi görebilen kimse yoksa bildirim `NO_RECIPIENT` (TargetKind `ROLE`) olur. Başka birine **sessizce düşmez**. Biri rolü alınca bildirim gider.
- **API.** Profil `overdueTargetRoleId`; genel bakışta `targetRoles` (yalnız yapılandırma yetkisi olana); bildirimde `step` ve `waitMinutes` (kuralın şu anki bekleme süresi; kural yürürlükte değilse boş).
- **Audit.** Profil: `OverdueTarget` = `ActingPeople` / `Role` (rol kimliği yazılmaz). Bildirim: `Rule` = `None` / `Referenced`. Kişi, rol veya kural adı yazılmaz.
- **Migration** `20261230105246_Rad008S3ChainAndOverdueTarget`. Down, zincir satırlarını korur: eski anahtar düz index olarak, eski şekil CHECK'i NOT VALID olarak geri gelir.
- **Web.**
  - Profil formunda "Süre aşımı bildirimi kime" seçimi. Listede artık olmayan bir rol uyarı rozetiyle görünür ve kaydetmeden önce yeniden seçilmelidir.
  - Profil özetinde hedef.
  - "Kimlere bildirildi" listesinde numaralı adımlar ve bekleme süreleri. 17 dil.

## Varsayımlar (kullanıcı soru istemiyor; makul varsayım)
- Zincirde her kural bir adımdır; aynı kişiye iki adım tek gelen kutusu kaydı üretir (anahtar müdahale+tür+kişi).
- Rol hedefinde alıcının `remoteops.read` ve gemi kapsamı yeterli; işlem yetkisi (`remoteops.write`) aranmaz. Şirket bir gözetmen rolünü bilgilendirmek isteyebilir.
- Rol hedefi erişilemezse geri dönüş (fallback) yoktur. Bu, UXF-10 "TargetUnavailable" davranışıyla aynıdır ve uyarı olarak görünür.
- **E-posta kanalı ve servis taşıması (UXF-05) bu pakette yok.** E-posta altyapısı (`IdentityMailOutbox`) ve servis kimlik doğrulaması kimlik oturumunun (`feature/local-identity-20261209`) alanındadır. O dal birleşip kararlaşınca S4 olarak ele alınır.

## Bağımsız QA (30.12.2026, alt-ajan, ac8175cf)
Blocker yok. Yarışlar (23505/40001 → `PostgresFailure.IsWriteConflict`), anahtar sözlüğü, Up migration, rol eşleşmesi ve kiracı kapsamı sağlam bulundu.
- **#1 major, düzeltildi.** Yapılandırma yetkisi olmayan okuyucuya rol listesi gelmiyor. Bu yüzden profil, canlı bir rolü de "rol artık yok" uyarısıyla gösteriyordu. Artık nötr metin görünüyor: "Bir rol (yalnız yapılandırma yetkisiyle görülür)". Vitest vakası eklendi.
- **#2 major (yalnız geri alma), belgelendi.** Down'dan sonra S2 kodu bir müdahalenin birden çok adım satırında hata verir. Bildirimler tarihçedir; migration bunları silmez. Geri alma prosedürü: S2 kodunu çalıştırmadan önce `RemoteOperations:Monitor:Enabled=false` yapılır ve Up yeniden uygulanana kadar böyle kalır. Bu, migration yorumunda da yazıyor.
- **#3 minor, kabul edildi ve belgelendi.** Henüz vadesi gelmemiş bir kural ya da sürekli `NO_RECIPIENT` kalan bir adım, müdahaleyi okuma kümesinde tutar. Sınıra ancak kiracı başına 1000'den fazla açık müdahaleyle ulaşılır.
- **#4 minor, düzeltildi.** Onayda rol kontrolü artık yetkinin yeniden okunmasından (`Recheck`) sonra yapılıyor; yetkisi alınan onaylayan 403 alır.
- **#5 minor, düzeltildi.** Rolün hâlâ canlı olduğu bildirim işleminin içinde yeniden kontrol ediliyor.
- **#6 minor, düzeltildi.** Etiket "kural bekleme süresi: N dk" oldu; kuralın bugünkü süresi olduğu açık.
- **#7 nit, düzeltildi.** İpucundaki alıntı rozet metniyle aynı (17 dil). **#8 nit, düzeltildi.** `waitMinutes` ≥ 1.
- **#9 nit, açık.** PG testi paylaşılan kiracıda; sınıf içinde testler sıralı koşuyor.

Düzeltme sonrası (yerel): build 0/0, pending yok, API unit 1020/1020, Domain RAD-008 35/35, vitest RemoteOperations + i18n 108/108, tsc/eslint/i18n temiz.

## Gerçek doğrulama (30.12.2026, yerel)
| Kontrol | Sonuç |
|---|---|
| Solution build (Release) | 0 hata / 0 uyarı |
| `has-pending-model-changes` | değişiklik yok |
| Domain tam | 3675/3675 (RAD-008 trait 35/35) |
| Persistence unit | 421/421 (bildirim guard 4/4) |
| API unit (Integration hariç) | 1020/1020 |
| Script'ler (i18n_untranslated, s1_audit_contract, endpoint_profiles, pre_pilot_security_gate, regression_inventory) | 44/44 |
| vitest RemoteOperationsWorkspace | 21/21 (QA sonrası 22/22); i18n + NoticeBell + NotificationEscalationRules 102/102 |
| tsc -b / eslint (değişen dosyalar) / i18n eksik anahtar | 0 / temiz / 0 |
| PG `RemoteOperationMonitorApiTests` (yeni `S3_each_due_rule_...` dahil) | yerelde DEFERRED (Docker kapalı); CI 52738075224'te GEÇTİ |

## Açık / sonraki
- S4 adayları: e-posta kanalı ve kişi bazlı kapatma tercihi; entegrasyon için oturum+CSRF dışı servis taşıması (UXF-05). İkisi de kimlik dalına bağlıdır.
- İnsan/uzman kararları açık (tasarım §5): MASS Code terimleri, açılış kuralları ve süreleri (DPA), alarm protokolü, saklama süresi.
