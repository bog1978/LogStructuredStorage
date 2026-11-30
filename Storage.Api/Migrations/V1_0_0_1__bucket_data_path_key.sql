-- Ключ тома хранения для корзины. NULL означает «использовать DefaultVolume из конфигурации»,
-- поэтому значение по умолчанию в БД не задаётся: ключ тома — это настройка, а не данные.
ALTER TABLE bucket
    ADD COLUMN IF NOT EXISTS data_path_key VARCHAR(32);
