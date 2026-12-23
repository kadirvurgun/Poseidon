---
key: required-certificates
title: Zorunlu sertifikalar
roles: [Tenant Admin]
permissions: [config.read, config.draft, config.approve]
related: [ports, suppliers, ptw-work-types]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Şirketinizin gemilerde bulunması gereken sertifikaları ve hangi gemilere uygulandıklarını tanımlarsınız. Diğer ekranlar bu listeyi seçenek olarak sunar. Sertifika panosunda eksik sertifikalar hesaplanırken yalnız onaylı sürümdeki kayıtlar seçilebilir.

## Kim kullanır
- **Parametre taslağı yetkisi olan kişi:** yeni sürüm girer, kayıt ekler, düzeltir veya çıkarır.
- **Parametre onay yetkisi olan başka bir kişi:** taslağı onaylar veya geri çeker.
- **Okuma yetkisi olanlar:** listeyi görüntüler ve dışa aktarır.

## Başlamadan önce
- Liste sürümlüdür. Her değişiklik bir taslak sürüm oluşturur ve taslağı giren kişi kendi taslağını onaylayamaz.

## Adım adım
1. Liste, kullanımdaki sürümün kayıtlarını ve bekleyen taslağın eklediği, değiştirdiği veya kaldırdığı kayıtları durumuyla gösterir; arama, sıralama, filtre ve dışa aktarma kullanılabilir.
2. Satırı açınca kayıt salt okunur görünür. **Yeni** ile kod ve ad, gemi türü girin; **Düzenle** ile adı düzeltin. Kod büyük harf, rakam, tire veya alt çizgi içerir.
3. **Sil** kaydı bir taslak sürümden çıkarır; kullanımdaki sürüm onaya kadar değişmez.
4. **Sürümler ve onay** düğmesinde liste başlığını ve dayanağını girin, geçmişi görün. Başka bir yetkili gerekçe yazarak taslağı orada onaylayınca yeni sürüm kullanıma girer.

## Durumlar ne anlama gelir
- **Kullanımdaki sürüm:** diğer ekranların sunduğu kayıtlar.
- **Onay bekleyen taslak:** henüz kullanılmayan değişiklikler.
- **Onaylı sürüm yok:** liste diğer ekranlarda seçilemez.

## Yapamazsınız / dikkat
- Bir kaydın kodu sonradan değiştirilmemelidir; kayıtlı işlemler kodu ve kullandıkları sürümü saklar. Adı düzeltmek için kodu koruyun.
- Başka bir kişinin taslağı beklerken yeni değişiklik giremezsiniz.

## Sorun olursa
- **Kayıt başka biri tarafından değiştirildi:** sayfayı yenileyip yeniden deneyin.

## İlgili sayfalar
