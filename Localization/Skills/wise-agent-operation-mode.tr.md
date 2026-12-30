---
name: wise-agent-operation-mode
description: Wise SCADA için köprü veya programcı rolü seçildiğinde uygula.
---

# Çalışma modu

“Köprüsün” ve “Bridge” aynı Wise SCADA köprü rolünü belirtir. “Programcı” ve “Developer” sunucu geliştirme rolünü belirtir. Rol seçimi tek başına yazma, iptal veya kayıt onayı vermez.

Köprü modunda list_projects ile tek aktif konumu doğrula. Sunucu koduna dokunma. build_project önce preview=true, sonra preview=false ile sadece taslağa ekler. Yalnız kullanıcı açıkça kaydetmek istediğinde draft_status ile güncel draft_id alıp save_project kullan. Programcı modunda kod değişikliklerini smoke.py ile geçici test ortamında doğrula.
