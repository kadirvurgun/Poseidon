# SCREENS-WAVE-7 — kapalı adımların açılması, yedinci dalga

**Durum:** LOCALLY_VALIDATED_QA_RECHECK_AND_CI_PENDING, kabul edilmedi. Canonical sayım değişmez (114/121 iş, 932/970 SP).

Dal `integration/full-screens-7-20261204` (taban: dalga 6).

| Paket | İçerik | Rapor |
|---|---|---|
| Yönetişim | Şirket kuralları; değişiklik yönetimi, varış, sefer kapatma ve yönetim gözden geçirmesi adımları | `OPEN-GOVERNANCE.md` |
| Personel | Şirket ayarları, izin hakkı, vardiya takibi, yer değişikliği, kontrol listesi | `OPEN-HR.md` |
| Otomasyon | İş akışı çalıştırma, onaylı bağlantının kullanılması | `OPEN-AUTOMATION.md` |

## Bağımsız QA, `44742235` (04.12.2026): REJECT

Bulguların hepsi kodda doğrulandı, yanlış bulgu yoktu. Kapatılanlar:

**Engelleyici**

1. Varış serbest bırakma: kaynaklar serbest bırakmada yeniden okunur. Değerlendirmede olmayan her açık nokta ve yapılamayan okuma `assessment_stale` verir.
2. Personel ayarı: kullanımdan kaldırma bütün sürümleri o gün bitirir. Aynı günü iki ayar yönetemez (`hr_rule_period_overlap`). Eski veride iki ayar kalmışsa sunucu hatası yerine adlı ret döner.
3. Yönetim gözden geçirmesi: sorumlu, kendi taahhüdünü iptal edemez. Herhangi bir metni yazan veya gönderen incelemeyi kapatamaz. Katılım kaydeden tutanağı onaylayamaz. Veritabanı koruması da aynı kuralları uygular.
4. Personelde kendi hakkında karar: hesaba bir zamanlar onaylanmış her bağ sayılır. Bağlı hesap kendi bağını bitiremez. İzin, izin iptali, izin bakiyesi, devamsızlık, yer değişikliği ve kontrol listesi dahildir.
5. İş akışı: oy verildikten sonra iptal edilen çalışma aynı gönderim için yeniden başlatılamaz (`workflow_cancelled_after_vote`); ekran nedeni yazar.

**Diğer**

- İş akışı sorumlusu kaydın yazarıysa iptal, devir ve görevlendirme yapamaz. Görevlendirme yalnız kişi eksikken ve onaylı metinlerde adı geçen kişilerle yapılır.
- Entegrasyon işçisi yalnız kullanımdaki bağlantıların çalışmalarını sıraya alır, süresi dolan istekleri her turda kapatır, hata veren satırı beş dakika bekletir.
- Entegrasyon incelemesi: tekrarlanan çalışmanın bütün başlatanları dışarıdadır. Zamanlanmış çalışmayı tanımı yazan veya kullanıma alan kabul edemez; reddedebilir.
- Yazarlık birikir: geri çekilen, iptal edilen ve önceki sürümlerin yazarları şirket kuralında, iş akışı ayarında ve personel ayarında yeni metni onaylayamaz.
- Doğrulanmış gelmeme ile doğrulanmış devam kaydı aynı vardiyada bulunamaz. Yanlış gelmeme kaydını, bildirmeyen bir kişi geri çevirir.
- Vardiya toplamı: bir vardiyanın devamı veya molası bilinmiyorsa toplam "bilinmiyor" olur, sıfır olmaz.
- Dışa aktarımda içerik gönderildikten sonra gelen 408, 425, 429 ve 5xx yanıtı bilinmeyen sonuçtur; kendiliğinden tekrarlanmaz.
- `RiskCommands` ve personel komutlarında hesap commit öncesi bir kez daha çözülür. Bu yalnız yapılandırmadaki değişikliği görür: istek sürerken veritabanında askıya alınan üyelik veya kaldırılan yetki ancak sonraki istekte etkili olur (bulgu 13 kısmen kapandı, açık).
- Değişiklik yönetimi: kaydedilmiş iş olmadan doğrulama yapılamaz. Risk değerlendirmesi değiştiyse veya geçici süre dolduysa doğrulama ve kapatma durur; çıkış yolu geri dönüş istemektir.
- Vardiya dönemini, o dönemde devam kaydı giren kişi kapatamaz. Doğrulayan kapatabilir: iki hesapta başka kimse kalmaz.
- Veritabanı: iş akışı oyları ve olayları ile entegrasyon olayları değiştirilemez (`20261204175317_Wave7QaGuards`).

## İki hesapla deneyenin göreceği

- Roller değişmemeli: bir hesap hep yazar, öteki hep onaylar. Rolleri değiştiren iki hesap, ikinci sürümde `separation_of_duties` alır ve üçüncü hesap gerekir.
- Zamanlanmış entegrasyon çalışmasını kabul etmek için üçüncü hesap gerekir. Elle başlatılan çalışmada yazan başlatır, öteki kullanıma alır ve inceler.
- Vardiyada bir hesap kaydeder ve kapatma ister, öteki doğrular ve kapatır. İki hesap da kayıt girdiyse birinin kaydı iptal edilip diğerince girilmelidir.
- Toplantıda katılımı yazan hesap kaydetmelidir; onaylayan hesap kaydederse tutanağı onaylayacak kimse kalmaz.

## Kuralı değiştiği için değiştirilen eski testler

- `CompanyRulePolicyTests`: ölçütü karşılanmayan doğrulamada artık `recorded_fact` da eksik sayılır.
- `OpenGovernanceApiTests`: değişiklik akışında adım sayısı 5 yerine 7 (önce kayıtsız doğrulama denenir); katılımın bir bölümünü onaylayan olmayan üçüncü kişi kaydeder.
- `HrShiftCaseApiTests`: doğrulanmış gelmeme artık "kaydı olmayan vardiya" sayılmaz; dönemi üçüncü hesap kapatır.
- `WorkflowRunApiTests`: kişi eksik değilken görevlendirme artık reddedilir; eksikte yalnız adı geçen kişi görevlendirilir.
- `IntegrationRunApiTests`: yazan ve kullanıma alan hesaba inceleme yetkisi verildi, ret bu yetkiyle de denetlenir.

## Doğrulama (yerel, 04.12.2026, Windows, Docker kapalı)

| Kontrol | Sonuç |
|---|---|
| Release build, EF model farkı | 0 hata, 0 uyarı; fark yok |
| Domain / Persistence / API (Integration hariç) | 2109 / 260 / 655 geçti |
| Typecheck, lint, OpenAPI ve `api.d.ts` | temiz, yeniden üretildi |
| Vitest, tam koşu | 3664 geçti, 9 hata; hepsi `offline-shell-build` (yerel Node 22, bilinen durum) |
| Gizli bilgi taraması, çeviri denetimi, rota envanteri | değişen dosyalarda gizli bilgi bulgusu yok (incelenmiş tarama yalnız CI’da koşar); eksik veya fazla çeviri anahtarı yok; 196/196 rota |
| PostgreSQL testleri, yeni migration gerçek sunucuda, tarayıcı, üretim derlemesi | DEFERRED, CI. Yeni PostgreSQL testleri hiç koşmadı |

## Açık

- **Davet edilen hesaplar seçilemez (QA bulgusu 14, bilerek bu pakette yapılmadı):** veritabanındaki davetli hesaplar sorumlu, onaylayan veya görevli olarak listelenmez. Yalnız yapılandırmadaki üyelikler seçilebilir.
- Gelmeme ile devam kaydının çelişmesi veritabanı tetikleyicisiyle değil, komut denetimi ve SERIALIZABLE işlemle engellenir.
- Entegrasyon işçisinin bekletme listesi bellektedir; sunucu yeniden başlarsa hatalı satır hemen bir kez daha denenir. Bekletmenin kendi testi yoktur.
- Onaylı metinlerde uygun kişi kalmadıysa iş akışı iptal edilir. Oy da verildiyse karar yalnız modülün sayfasında verilir veya kayıt yeniden gönderilir.
- Üyelik durumu işlem içinde veritabanından taze okunmuyor (bulgu 13; `CrewComplianceEndpoints` ve parametre kararı da aynı sınırda).
- Yeni risk revizyonu, yapılmış kalıcı bir değişikliği geri almaya zorlar; "yeni risk revizyonuyla yeniden incele" adımı yok. Süre bitişi nedeni ekranda sürekli görünmüyor.
- Kaynakları okuyamayan kişinin varış değerlendirmesi, serbest bırakmada sürekli `assessment_stale` verebilir; başka biri değerlendirmelidir.
- `ownDraft` metni önceki sürümün yazarına da "bu sürümde çalıştınız" diyor. Kontrol listesi taslağının süreci değişince yazarlar, aynı izin türünün yeni kodlu ayarında eski yazarlar taşınmıyor. Sözleşme ve istihdam kararlarında kişinin kendisi denetlenmiyor. İş akışında devretme onaylı listeyle sınırlı değil.
- Delta QA, CI, UAT, TR/EN dışı dillerin ve kılavuzların insan incelemesi, PO kabulü.

## Yeniden bağımsız QA, `e02682cc` (04.12.2026): ACCEPT-WITH-NOTES

Zorunlu beş bulgu kapandı. Teşhis koşusu 47399655737: 144 persistence ve 81 API testinin 80'i geçti. Düşen `Hr_past_plan_...` test hatasıydı: kapatmayı isteyen hesap dönemi yeniden açmaya çalışıyordu, sunucu bunu haklı reddetti. Test üçüncü hesapla açar ve reddi ayrıca denetler; sunucu kuralı değişmedi. Kalan notlar "Açık" bölümünde.
