# Claude handoff — ürünleşme (product-ux)

STATUS: IN_PROGRESS
Güncelleme: 2026-12-11 02:10 (etkileşimli oturum, kullanıcı talebi)
in_progress: (yok)

## Görev
Kullanıcı 11.12.2026: uygulamayı profesyonel satılabilir hale getir. Menü İşlemler/Raporlar/Tanımlamalar/Altyapı; her işlem sayfası önce grid (filtre, sırala, sayfala, Yeni/Görüntüle/Düzenle/Sil); müşteri kendi ana verisini (gemi vb.) tanımlayabilsin. 5 saatlik zamanlanmış oturumlarla devam.
- Analiz ve paket listesi: `docs/analysis/product-ux-gap-20261211.md` (bölüm 3 = iş sırası).
- PO aday geliştirmeleri: `docs/requirements/po-rad-20261210.md` (UX/MD paketlerinden sonra RAD-001/002/004/015).

## Dal ve kurallar
- Dal: `feature/product-ux-20261211`, worktree `.runtime/worktrees/product-ux`, taban `feature/local-identity-20261209` @ 3c9d22b1.
- Kimlik (Keycloak kaldırma) kullanıcının **başka oturumunda** `feature/local-identity-20261209` (PR #72) dalında sürüyor. O dala ve `.runtime/worktrees/local-identity` worktree'sine **dokunma**. O dal ilerlerse buraya `git merge origin/feature/local-identity-20261209` ile al (rebase yok). Kimlik/oturum dosyalarını (`backend/Poseidon.Api/LocalIdentity*`, `frontend/src/identity/*`) değiştirme.
- PR: büyük paket mantığı. Bu dal push edilir (CI koşar); PR, PR #72 birleştikten sonra main'e tek bundle PR olarak açılır.
- Test: paket sonunda hedefli testleri gerçekten koş (vitest ilgili dosyalar, dotnet hedefli sınıf). Docker yanıtsızsa PG testleri DEFERRED. PASS uydurma.
- Kota: `usage.json` `fiveHourPct` ≥95 → dur, bu dosyayı güncelle, commit/push. ≥90 → yeni alt-ajan yok. En fazla 3 alt-ajan.

## Sıradaki iş (sıra)
1. **CI**: dal push edildi; `Application foundation` koşusunu izle. MD-01 PG entegrasyon testleri (`tests/Poseidon.Api.Tests/VesselRegistryTests.cs`, 4 test) yerelde Docker yanıtsız olduğu için DEFERRED; kanıt CI'dan gelecek. Kırmızıysa CI protokolü.
2. **MD-01 kalanları**: (a) bağımsız QA (yazar ≠ inceleyici alt-ajan) MD-01 backend+UI; (b) pasif gemi seed fixture'ı (sentetik, idempotent); (c) gemi seçici/araç değiştiricide pasif gemileri gizle veya işaretle (şu an yalnız tanım ekranı durumu gösteriyor); (d) RAD-006 kimlik geçmişi (ad/bayrak/sahip değişiklikleri: Vessel ad değişikliği audit + mevzuat profili revizyon geçmişinden birleşik zaman çizelgesi); (e) `status_unchanged` 409 için UI'da ayrı mesaj (şu an genel çakışma metni).
3. **UX-02** ListPage/RecordPage kabuğu: MD-01'deki `VesselRegistryWorkspace` kalıbını (liste → /new, /<id>, /<id>/edit, `go()` ile sayfa içi geçiş, kirli form koruması) ortak bileşene çıkar.
4. **UX-03** menü yeniden yapılandırma (İşlemler/Raporlar/Tanımlamalar/Altyapı). `definitions` bölümü MD-01 ile açıldı (menu-v2.ts); Şirketler, Departman, Pozisyon, Kod listeleri vb. bu bölüme taşınacak; SettingsNav'a "Tanımlamalar" kategorisi.
5. MD-02 → MD-03 → MD-04 → OP-01…06 → RPT-01 → SET-01 → RAD paketleri.

## UAT notu
`esra` UAT sunucusunda açılmış gerçek PO hesabı, kodda seed yok. Yeni gemi eklemek için hesabın `directory.write` + kiracı geneli yönetim yetkisi olan bir rolde olması gerekir (Ayarlar › Kullanıcılar ve yetkiler). Dağıtımdan sonra kontrol et.

## Yapılanlar
- 11.12 ~02:00 **MD-01 Gemiler ve römorkörler** (commit a8835746 backend, ce91e366/0f4ea70d/74648c9e/fceb55c0 UI): `Vessel.Status/StatusChangedAt/StatusReason` + migration `20261210213711_VesselRegistryStatus`; `GET /api/v1/vessel-registry` (+`/{id}`), `POST /api/v1/vessels/{id}/status`; yeni menü bölümü Tanımlamalar › Gemiler ve römorkörler (`/app/vessel-registry`), EntityGrid listesi, kayıt görünümü, pasife alma/aktifleştirme, TR/EN yardım. Yerel: Release build 0 uyarı; Domain 2457/2457; Persistence unit 310/310; EndpointProfileRegistry 4/4; WorkspaceMenuLabelTests 1/1; script test_s1_audit_contract + test_endpoint_profiles OK; vitest product+components+i18n+help 4635/4635. Tam vitest: 9 hata yalnız `scripts/offline-shell-build.test.ts` (bilinen Node 22 yerel ortam farkı, CI Node 26; ürün kusuru değil). PG entegrasyon DEFERRED (Docker yanıtsız).
- 11.12 ~01:00 **UX-01 EntityGrid** (ce4c7ea5): sıralama/sütun filtresi/sayfalama/seçim/komut çubuğu/onay/çift tık/CSV/URL durumu, 17 dil; pattern testleri 37/37.
- 11.12 00:30: analiz + RAD belgesi yazıldı, PO belgesi `docs/requirements/sources/` altına kopyalandı. Kod değişikliği yok.
