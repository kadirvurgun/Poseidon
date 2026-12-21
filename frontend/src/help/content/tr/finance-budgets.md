---
key: finance-budgets
title: Bütçeler
roles: [Management, Technical Superintendent, Purchasing]
permissions: [finance.read, finance.budget.write, finance.budget.approve]
related: [finance-invoices, purchase-orders, finance-settings]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Bir masraf merkezinin bir yıllık parasını bir gemi veya ofis için ay ve kategori bazında planlar, bunun ne kadarının siparişlerle bağlandığını ve onaylı faturalarla harcandığını görürsünüz.

## Kim kullanır
- **Bütçe yazma yetkisi olan kişi:** bütçeyi hazırlar.
- **Bütçe onay yetkisi olan başka bir kişi:** onaylar.
- **Okuyucular:** planlanan, bağlanan, gerçekleşen ve kalan tutarları izler.

## Başlamadan önce
- **Finans ayarları** sayfasında ana para birimini onaylatın. Onsuz diğer para birimlerindeki tutarlar çevrilmez.
- Masraf merkezlerini ve kategorileri şirket içinde kararlaştırın.

## Adım adım
1. **Yeni**yi, ardından gemiyi veya ofisi, yılı ve masraf merkezini seçin.
2. Her ay ve kategori için planlanan tutarla bir satır ekleyin. Taslağı kaydedin.
3. Onaya gönderin. Başka bir kişi onaylar veya gerekçeyle geri gönderir.
4. Onaylı bir bütçeyi değiştirmek için **Yeni sürüm**ü seçin. Yıl ve masraf merkezi aynı kalır; yeni sürüm onaylanınca eskisinin yerini alır.

## Durumlar ne anlama gelir
- **Taslak, Gönderildi:** henüz yürürlükte değildir.
- **Onaylı:** bu yıl, masraf merkezi ve gemi için yürürlükteki bütçedir.
- **Reddedildi, Yerine yenisi geldi, Geri çekildi:** kayıt için saklanır.
- **Bilinmiyor:** bazı faturalar kaydedilmiş kuru olmayan başka bir para birimindedir. Tutarları bilinmez, sıfır değildir.

## Yapamazsınız / dikkat
- Bütçeyi yazan kişi onu onaylayamaz.
- Her yıl, masraf merkezi ve gemi için yalnız bir açık veya onaylı bütçe olur. Değişikliği yeni sürüm olarak yapın.
- Gerçekleşen yalnız onaylı alış faturalarından, bağlanan yalnız henüz faturalanmamış onaylı siparişlerden gelir.
- Onay, kişileri İK hesap bağlantılarıyla karşılaştırır: onaylayanın ve her yazarın onaylı bağlantısı olmalı ve hiçbir yazar onaylayanla aynı kişi olmamalıdır.
- Taahhüt, sipariş fiyatlarından gelir. Fiyat yetkisi (`purchase.price.read`) yoksa taahhüt, kalan ve kullanım yüzdesi gizli görünür, asla sıfır olarak değil.
- Örnek verideki bütçe, biri değiştirip kaydedene kadar gönderilemez ve onaylanamaz.
- POSEIDON yasal bir muhasebe defteri değildir: büyük defter, yevmiye kaydı veya vergi beyannamesi yoktur.

## Sorun olursa
- **Zaten açık veya onaylı bir bütçe var:** onu açıp **Yeni sürüm**ü seçin.
- **Bilinmeyen tutarlar:** eksik döviz kurunu faturada kaydedin veya ana para birimini onaylatın.
- **Kayıt başka biri tarafından değiştirildi:** sayfayı yenileyip yeniden deneyin.

## İlgili sayfalar
