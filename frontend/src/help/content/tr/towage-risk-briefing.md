---
key: towage-risk-briefing
title: Römorkaj risk ve brifing
roles: [Tug Master, Master, Crew, Tug Operations Coordinator]
permissions: [mode.tug, tug.read, tug.write, hse.risk.read]
related: [towage-plan, tug-readiness, towage-execution, tug-operations-offline]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Bu sayfa, gönderilmiş bir römorkör işi için **römorkaj risk ve brifing kaydını** hazırlar, yayımlar ve katılımcı **teyitlerini** toplar. Cevapladığı soru şudur: "Brifingde hangi koşullar, tehlikeler, önleyici ve hafifletici bariyerler, işi durdurma yetkisi ve acil durum düzenlemeleri konuşuldu, bağlı risk değerlendirmesi hangi durumda ve her katılımcı yayımlanan revizyonu teyit etti mi?" Brifing yayını, görevlendirilmiş Kaptan veya Römorkör Kaptanı'nın insan kaydıdır; GO kararı veya çalışma izni değildir. Eksik brifing READY durumunu engeller.

## Kim kullanır
- **Tug Master / Kaptan:** brifingi hazırlamak, yayımlamak ve risk/brifing tamamlanmadan READY kararı verilmemesini sağlamak için (13.03 §3).
- **Mürettebat ve diğer katılımcılar (kılavuz kaptan, zabit, güverte personeli, makinist):** yayımlanan brifingi doğru rol bağlamında teyit etmek veya itiraz etmek için (13.03 §6).
- **Römorkör operasyon koordinatörü:** brifing ve teyit durumunu izlemek için (13.03 §7).

## Başlamadan önce
- Sayfa, görebildiğiniz tüm römorkörlerin gönderilmiş işlerini listeler; römorkör seçiliyken aynı liste yalnız onun işlerini gösterir. Brifing durumu sütunu brifingin hangi aşamada olduğunu gösterir. Satır brifingi okumak üzere açar; taslakta **Düzenle** düğmesini kullanın.
- Bu işin **Römorkaj operasyon planı** onaylanmış olmalı ve bağlı risk değerlendirmesi onaylanmış olmalıdır; aksi halde brifing yayımlanamaz.
- Yayımlamak için koordinatör römorkör için sunucuda kayıtlı bir **Görevlendirme** (Römorkör Kaptanı veya Kaptan) gerekir. Yayımlamak ayrıca risk değerlendirmesi okuma yetkisi ve koordinatör römorkörde römorkör yazma yetkisi gerektirir. Teyit yalnız katılımcı listesindeki kişiler içindir.

## Adım adım
1. Üst satırda **Durum**, **Revizyon**, **Teyit**, **Risk durumu** ve **Plan durumu** bilgilerini okuyun.
2. **Hazırlık girdisi (eksik brifing READY durumunu engeller)** listesinde hazırlık kapısına giden sonuçları ve gerekçe kodlarını görün.
3. **Brifingde teyit edilen koşullar** (hava durumu, akıntı, görüş mesafesi), **Tehlikeler**, **Önleyici bariyerler**, **Hafifletici bariyerler**, **İşi durdurma yetkisi** ve **Acil durum düzenlemeleri** bölümlerini doldurun.
4. **Risk değerlendirmesi** alanından kaydı numarası ve adıyla seçin; **Katılımcılar** bölümünde **Ekle** ile her **Kişi** ve **Rol** için listeden seçim yapın. Yalnız bu işi okuyabilen kişiler listelenir. İsim görme yetkiniz yoksa rol ve kısa kayıt numarası görünür.
5. **Taslak oluştur** veya **Taslağı kaydet** ile kaydedin; **Gönderim öncesi eksikler** listesi boşalınca **Görevlendirme** seçip **Brifingi yayınla** düğmesine basın.
6. Katılımcı olarak yayımlanan revizyonu okuyun ve **Teyit et** düğmesine basın. Katılmıyorsanız en az 10 karakterlik **Gerekçe** yazıp **İtiraz et** düğmesine basın.
7. Brifingi değiştirmek gerekirse gerekçe yazıp **Değiştir** düğmesini kullanın. **Teyitler** ve **Revizyonlar** listeleri geçmişi gösterir.

## Durumlar ne anlama gelir
- **Taslak / Yayınlandı:** brifingin durumu. Yayınlandı, teyitlerin başlayabileceğini gösterir; tek başına hazırlık sonucu değildir.
- **Yayınlanmadı / Beklemede / Tamamlandı / İtiraz edildi:** katılımcı teyitlerinin durumu. Yalnız tüm katılımcılar yayımlanan revizyonu teyit ettiğinde **Tamamlandı** olur.
- **Onaylandı ve teyit edildi / Dikkat / Engellendi / İnceleme gerekli:** bağlı risk değerlendirmesinin durumu.
- **Geçti / Kaldı / Bilinmiyor:** hazırlık kapısına giden kontrol sonucu. Eksik veya yayımlanmamış brifing ve bekleyen teyit **Kaldı** olarak READY durumunu engeller.

## Yapamazsınız / dikkat
- Risk ve brifing tamamlanmadan ve katılımcı teyitleri kaydedilmeden READY kararı verilmez (13.03 §3).
- Bir itiraz teyit durumunu **İtiraz edildi** yapar ve hazırlık kapısına Kaldı gönderir; böylece READY ve GO engellenir. Gerekçe **Teyitler** listesinde görünür. Aynı revizyon için teyit değiştirilemez; itirazı kaldırmak için brifing değiştirilir (yeni revizyon), yeniden yayımlanır ve tüm katılımcılar tarafından yeniden teyit edilir.
- Plan veya risk değerlendirmesi brifingten sonra değişirse brifing yeniden gözden geçirilmelidir; eski teyitler yeni revizyon için geçerli değildir.
- Başkası adına teyit kaydedilmez; her katılımcı kendi teyidini verir (13.03 §6).
- Çevrimdışıyken bu sayfadan komut gönderilmez. Teyit, **Römorkör çevrimdışı operasyonlar** sayfasında kuyruğa alınabilir.

## Sorun olursa
- **"Zorunlu bölümler eksik." mesajı:** eksik kodları tamamlayın; plan ve risk değerlendirmesinin onaylı olduğunu kontrol edin.
- **"Kayıt değişti" mesajı:** **Yeniden yükle** ile güncel brifingi inceleyin.
- **"Sonuç bilinmiyor" mesajı:** **Yeniden dene** aynı isteği tekrar gönderir.
- **Yetki yok:** rol, römorkör ve görevlendirme bağlamınızı kontrol edin; gerekirse kiracı yöneticisine başvurun (13.03 §10).

## İlgili sayfalar
