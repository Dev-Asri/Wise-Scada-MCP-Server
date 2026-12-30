---
name: wise-auto-scada-design
description: Açık TIA Portal projesinden gerekli PLC tag ve DB alanlarını otomatik seçip hibrit Wise SCADA ekranları (yerel bileşenler + AI görselleri + WebView2 SVG/HTML5) tasarlarken uygula.
---

# TIA Portal → Hibrit Wise SCADA Otomatik Tasarım

1. **Bağlamı doğrula:** `list_projects` ile aktif Wise SCADA projesini, `list_networks` / `list_alarms` / `list_recipes` / `list_triggers` / `list_users` / `get_script` ile mevcut yapıyı, `list_tia_sessions` ve `read_tia_project` ile açık TIA Portal projesini ve PLC'sini doğrula. Wise SCADA özellik veya adresleme ayrıntısı gerektiğinde `search_docs` aracını kullan.
2. **Fonksiyonel grupları çıkar:** `list_tia_tags` ve `get_tia_db` ile PLC etiketlerini ve Standard DB'leri analiz et. Makine/proses yapısına göre 3–6 net operatör sayfası planla (örn. `AnaEkran`, `IsiKontrol`, `ManuelEmniyet`, `Recete`, `Alarmlar`).
3. **Sadece gerekli etiketleri ve altyapıyı aktar:** 2.000 tagın tamamını değil, tasarlanan sayfalarda gerçekten kullanılacak PLC tag ve Standard DB alanlarını seç. Her etiketi Wise SCADA Profinet adres biçimiyle (`M 602.0`, `MW 708`, `I 0.0`, `Q 2.0`, `DB15.DBW0`, `DB6.DBD20`) ve `"network": "Profinet"` ile `build_project` planına ekle (`list_tags` ile mevcut ad/adres çakışmalarını kontrol et, varsa `"update": true` kullan). Gerektiğinde `networks` (Modbus TCP/UDP/RTU, OPC UA Client, Profinet), etiketlerde `historicals` veri kaydı, `recipes`, `triggers` ve `users` tanımları ile mevcut nesnelerde `update: true` / `delete: true` işlemlerini kullanabilirsin.
4. **Hibrit ekran tasarımı yap:**
   - **Ekran çözünürlüğü ve ölçekleme:** Hedef panel/monitör çözünürlüğü belirtilmedikçe `1024x768` (standart operatör paneli) kullan; `1920x1080` gibi büyük çözünürlükleri yalnızca açıkça istendiğinde seç. Mevcut ekranı yeni çözünürlüğe uyarlamak için `"scale": true` ile `width` / `height` ver.
   - **Gezinme ve stil:** Üst/sol menü çubuğunda koyu renkli `Panel` + ekranlar arası geçiş için `Button` (`"navigate": "<HedefEkran>"`, isteğe bağlı `"navigate_mode": "Replace Existing" | "Dialog" | "New Window" | "Close"`), tutarlı `back_color`, `fore_color`, `font_family`, `font_size`, `font_bold` kullan.
   - **Yerel Wise SCADA kontrolleri:** Sayısal göstergeler için `CircularGauge`, `LinearGauge`, `NumericIndicator`, `Gauge`, `Trend`, `Label` (`unit` ekli); kontrol için `Button` (`tag`), `CheckBox`; alarm sayfası için `AlarmView`.
   - **AI görselleri (`PictureBox`):** Makineye özel P&ID/izometrik görsel üretip `add_image(name, source_path|base64)` ile taslağa ekle, ekrana `PictureBox` (`"image": "makine.png"`) yerleştir ve üzerine canlı etiket/butonlar konumlandır.
   - **İnteraktif SVG/HTML5 (`WebView2`):** Hareketli şemalar, çok bölgeli ısı haritaları veya modern proses göstergeleri için `WebView2` (`"html"` + `"tags": [...]`) kullan. HTML içinde `window.chrome.webview.addEventListener('message', e => { const d = JSON.parse(e.data); ... })` ile canlı verileri güncelle; komut göndermek için `window.chrome.webview.postMessage('SET|TagAdi|true')` kullan.
5. **Doğrula ve taslakta bırak:** Önce `build_project(preview=true)`, sonra `build_project(preview=false)` ile taslağa yaz; ardından `audit_project` ve `check_scripts` çalıştır. Kullanıcı açıkça kaydetmek istemedikçe `save_project` çağırma.

## Tema
Kullanıcı başka bir tema istemedikçe açık zemin, koyu okunaklı metin ve açık renkli menü kullan.

## Wise Symbol
Yerel nesne için list_symbol_categories, list_symbols veya search_symbols ile İngilizce ad ara (pump, valve, blower). preview_symbol ile katalog görselini kontrol et. add_symbol veya build_project içinde kind=Symbol ve tam symbol_id kullan. MCP sembollerinde set_symbol_style ile symbol_color ve symbol_on_color (#RRGGBB), bind_symbol_tag ile BOOL symbol_tag ayarla. Boş symbol_tag bağı kaldırır. Düzenleme araçlarında preview varsayılan olarak true, false taslak oluşturur. Script veya timer ekleme. Kayıt öncesi audit_project ve check_scripts çalıştır.
