---
key: position-definitions
title: Pozisyon tanımları
roles: [HR manager, Crew manager]
permissions: [hr.position.read, hr.position.write]
related: [people-workspace, training-plan, crew-qualification-review, crew-hr-dashboard]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Şirketin pozisyon kataloğunu tutar: kod, unvan, departman, rütbe/seviye ve gerekli sertifika ile yetkinlik referansları. Gemi pozisyonları bu kataloğa bağlanabilir.

## Kim kullanır
- **İK yöneticisi:** kataloğu okur (`hr.position.read`).
- **Yetkili İK kullanıcısı:** pozisyon ekler, düzenler, kullanımdan kaldırır ve gemi pozisyonlarını bağlar (`hr.position.write`).

## Başlamadan önce
- Kod büyük harf, rakam, nokta, tire veya alt çizgiden oluşur ve en fazla 32 karakterdir.
- Sertifika ve yetkinlik referanslarını her satıra bir tane yazın.

## Adım adım
1. **Yeni pozisyon** düğmesine basın.
2. Kodu, başlığı ve varsa departman ile seviyeyi girin.
3. Gerekli sertifika ve yetkinlik referanslarını yazın ve **Kaydet** düğmesine basın.
4. Listeden pozisyonu seçip gemi pozisyonlarından ilgili olanları **Bu pozisyona bağla** ile bağlayın.

## Durumlar ne anlama gelir
- **Etkin:** kullanılabilir; gemi pozisyonları bağlanabilir.
- **Kullanımdan kalktı:** yeni bağlantı yapılamaz; geçmiş korunur ve gerekçeyle yeniden etkinleştirilebilir.

## Yapamazsınız / dikkat
- Kod oluşturulduktan sonra değiştirilemez.
- Her düzenleme ve durum değişikliği gerekçe ister ve revizyon olarak saklanır; geçmiş silinmez.
- Referans listesi onaylı bir sertifika kataloğu değildir; şirket kendi referanslarını girer.

## Sorun olursa
- **Bu kod katalogda zaten var:** farklı bir kod seçin.
- **Kayıt siz bakarken değişti:** yeniden yükleyip tekrar deneyin.

## İlgili sayfalar
