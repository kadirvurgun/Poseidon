# PRODUCT-UX-28 — RAD-008-S1 uzaktan/yarı otonom operasyon: profil, olay günlüğü, müdahale kuyruğu

Durum: AUTHORED_LOCALLY_VALIDATED. Bağımsız QA yapıldı (1 blocker, 4 major, minor m1/m2/m6 düzeltildi). PG integration testleri yerelde DEFERRED (Docker yok); CI'da koşacak.
Kaynak: `docs/requirements/po-rad-20261210.md:16` (RAD-008), tasarım `docs/analysis/rad-008-remote-operations-20261230.md` §3/§6. Canonical 121 iş / 970 SP sayımına girmez.
Commit'ler: 6a2f66ec (backend), 6922d39c (QA düzeltmeleri), c881a26d (UI).

## Teslim edilen davranış
- POSEIDON gemiyi yönetmez, komut göndermez, karar vermez: kaydeder, alır, kuyruğa koyar.
- `RemoteOperationProfile` (gemi başına, revizyonlu, dört göz). Otonomi sınıfı müşteri tanımlı serbest kod; ROC bilgileri doğrulanmamış serbest metin; açılış kuralı `LINK_LOST`/`ALARM_RAISED` alt kümesi + isteğe bağlı alarm sınıfları; yanıt süresi (dk) `DueAt` hesaplar. Onay ancak başka bir kişi tarafından. Kapatma (RETIREMENT taslağı + ikinci kişi onayı) sonrası durum NOT_CONFIGURED. Aktif profil yoksa tüm yazma uçları 422 `remote_operations_not_configured`; ekran gri "yapılandırılmadı" gösterir, asla yeşil değil.
- `RemoteOperationEvent` append-only (guard + DB). Kaynak (`INTEGRATION`/`PERSON`), kaynak zamanı (UTC'ye çevrilir) ve alınış zamanı ayrı. (gemi, kaynak, dış kimlik) tekil → aynı olay iki kez gelirse tek kayıt.
- Alım `/events/ingest`: yalnız insan olmayan principal + `remoteops.ingest` (kiracı rol paketlerinde verilmez). İnsan 403 `integration_actor_required`. Yarış kaybı 503 + Retry-After.
- `InterventionRequest`: OPEN → CLAIMED → RESOLVED | HANDED_OVER. Kurala uyan olay aynı işlemde açar (aynı kaynak/tür/konu için canlı müdahale varsa ona bağlanır). `LINK_RESTORED` / `ALARM_CLEARED_BY_SOURCE` yalnız not düşer, kapatmaz. Üstlenme/çözme yalnız insan + `remoteops.write`; yalnız üstlenen kapatır; çözümde gerekçe + yapılan iş, devirde gerekçe + alıcı zorunlu. xmin ile eşzamanlı üstlenmede biri 409 alır. Commit öncesi yetki yeniden okunur.
- Audit yalnız kapalı kodlar; not, gerekçe, kaynak, ROC metni yazılmaz. Seed yok (varsayılan = kapalı).
- Web: `/app/remote-operations` (Operasyon › Kayıtlar), `remoteops.read` ile projekte edilir. Profil formu/onay/kapatma, olay ızgarası (tür/kaynak filtresi), müdahale ızgarası (durum filtresi, süre aşımı rozeti), müdahale sayfası (üstlen/çöz/devret). Yükleme/boş/hata/çevrimdışı/409 durumları. 17 dil, TR/EN yardım.

## Gerçek doğrulama (30.12.2026, yerel)
| Kontrol | Sonuç |
|---|---|
| Solution build (Release) | 0 hata / 0 uyarı |
| `has-pending-model-changes` | değişiklik yok (migration `20261230014143_Rad008RemoteOperations`) |
| Domain tam | 3662/3662 |
| Persistence unit | 417/417 |
| API unit (Integration hariç) | 1020/1020 |
| Script'ler (endpoint_profiles, pre_pilot_security_gate, regression_inventory, s1_audit_contract, i18n_untranslated) | 44/44 |
| vitest `RemoteOperationsWorkspace.test.tsx` | 14/14; etkilenen dosyalar 1582/1582 |
| tsc / eslint / i18n | temiz |
| PG `RemoteOperationApiTests` | DEFERRED (CI) |

## Açık / sonraki
- S2: UXF-10 süre aşımı yükseltmesi (şimdi yalnız `DueAt`/`Overdue` gösteriliyor); "LINK_LOST > N dk" gecikmeli açılış (S1 hemen açar); entegrasyon için oturum+CSRF dışı servis taşıması (UXF-05 bağlantısı); UI'da olaydan müdahale açma.
- İnsan/uzman kararları (tasarım §5) açık: MASS Code terimleri, açılış kuralları/süreleri (DPA), alarm protokolü, saklama süresi.
