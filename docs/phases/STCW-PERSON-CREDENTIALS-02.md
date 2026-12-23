# STCW-PERSON-CREDENTIALS-02: Belge türü kataloğu

Durum: **yerelde doğrulandı. PostgreSQL entegrasyon testleri CI'de (DEFERRED). Bağımsız QA bekliyor. Kabul edilmedi.** (21.12.2026)
Dal: `feature/stcw-person-credentials-20261221`

## Kaynak
- PO-20261219-02 (opsiyonel analiz):
  - "Belge türü kataloğu (yeni, Ayarlar altında)" (paragraf 79-99): alanlar;
  - paragraf 144-145: yeni ekran, dört göz onayıyla yayımlanır;
  - paragraf 231: katalog STCW belge türleriyle doldurulur.
- 53.01 §9.
- Plan: `docs/analysis/stcw-person-credentials-20261221.md` STCW-02.

## Teslim edilen davranış
- **Katalog (Ayarlar › Tanımlar › Belge türü kataloğu, `/app/credential-types`).** Her tür şu alanları taşır:
  - kod (benzersiz ve değişmez);
  - ad;
  - grup: CoC, Endorsement, CoP, Sağlık, Kimlik/seyahat, Şirket eğitimi;
  - STCW referansı;
  - varsayılan geçerlilik (ay);
  - süresiz olabilir mi (süresiz türde varsayılan geçerlilik girilemez);
  - endorsement gerekli mi;
  - uyarı kademeleri (gün; boşsa kiracı varsayılanı 90/60/30/7/0);
  - yerine geçen kodlar (örn. II/2 sahibi II/1 gereksinimini karşılar);
  - notlar.
- **Dört göz.**
  - Taslağı İK veya crewing (`crew.certificate.write`) yazar.
  - Yayımlamayı ve kullanımdan kaldırmayı `crew.catalog.govern` yetkili başka bir insan yapar.
  - Taslağın herhangi bir sürümünü yazan kişi yayımlayamaz: 409 `separation_of_duties`.
  - Yayımlanmış tür düzenlenmez; kullanımdan kaldırılıp yenisi yayımlanır. Bu kural hem API'de hem SaveChanges korumasında uygulanır.
  - Kod hiçbir durumda değişmez. Her değişiklik kişisiyle birlikte yalnız eklenebilen geçmişe yazılır.
- **Aday içerik.**
  - "Aday STCW türlerini yükle" düğmesi 30 STCW belge türünü `CandidateUnverified` taslağı olarak ekler. Kapsam: II/1-II/5, III/1-III/6, IV/2, V/1-1, V/1-2, VI/1-VI/6, I/9 sağlık, gemiadamı cüzdanı, pasaport.
  - Geçerlilik süreleri Sözleşme üst sınırlarına göre doldurulur: CoC ve CoP için 5 yıl, sağlık için 2 yıl.
  - Bu kayıtlar dört göz yayını olmadan etkin olmaz.
- **Kişi belgesine bağlantı.**
  - Kişi kartındaki belge formunda tür artık katalogdan seçilir; serbest metin kaldırıldı.
  - Kaydın kendi eski kodu yayımlı değilse listede "(?)" ile görünür kalır.
  - Gönderimde tür yayımlanmış katalogda yoksa 422 döner (`typeCode: credential_type_not_published`).
  - Türün kuralları gönderimde uygulanır: süresiz olabilir mi, endorsement gerekli mi.

## Testler
| Kontrol | Sonuç |
|---|---|
| Domain (CredentialTypePolicyTests dahil) | 2892/2892 tam koşu (önceki commit) + yeni sınıf 14/14 |
| API birim (Integration hariç) | 853/853 |
| Persistence birim (Integration hariç) | 360/360 |
| EF model kayması | `has-pending-model-changes`: değişiklik yok (migration `CredentialTypeCatalog`) |
| Sözleşme Python testleri (S1, kritik yazma, uç nokta profilleri) | 46/46 |
| Ön yüz typecheck (`tsc -b`) | 0 hata |
| vitest (hedefli: katalog, kişi belgesi, menü, kenar çubuğu, ayarlar, rota, arama, Chrome, i18n) | 13 dosya 412/412. Tam koşu, sistem belleği yetmediği için durduruldu; CI'da koşacak |
| PostgreSQL entegrasyon (`CredentialTypeApiTests`, güncellenen `PersonCredentialApiTests`) | DEFERRED → CI |
| Bağımsız QA | 23.12.2026 kod incelemesi (f49b5eb4): ACCEPT_WITH_FINDINGS. Major 1 (uç onay gereği katalogdan okunmuyordu) ve major 2 ("Geçerli" rozeti doğrulanmamış belgede olumlu görünüyordu) düzeltildi; minor 3–8 açık (liste `canVerify`, `Inconclusive` revizyonu, emekli türde doğrulama, sicil tarih filtresi, yorum, eksik negatif testler). |

Ek düzeltme: STCW-01 API testindeki iki PUT reddi POST yardımcısıyla gönderiliyordu ve CI'da 405 dönecekti. `HrPutRefused` ile düzeltildi.

## Açık kalanlar
- Eğitim-pozisyon matrisi gereksinimi ve pozisyondaki "Gerekli sertifikalar" henüz katalog koduna yabancı anahtarla bağlı değil. Bu bağlantı ve uygunluk hesabında yerine geçme kuralı sıradaki adımdır.
- Tür bazlı uyarı kademeleri saklanıyor ama bildirim motoru STCW-03'te bağlanacak.
- 15 dilde katalog metinleri İngilizce kopya.
- STCW-03, STCW-04 ve STCW-05 açık.

Yazılım hiçbir belgeyi idare adına geçerli saymaz. Aday içerik bir insan yayımlayana kadar etkin değildir.
