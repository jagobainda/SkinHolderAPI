-- Run once on the selected SkinHolder business database, with none of these index names present.
CREATE INDEX ix_registros_userid_fechahora_registroid ON registros (userid, fechahora, registroid);
CREATE INDEX ix_useritems_userid_itemid ON useritems (userid, itemid);
CREATE INDEX ix_itemprecio_registroid_useritemid ON itemprecio (registroid, useritemid);
CREATE INDEX ix_itemprecio_useritemid_registroid ON itemprecio (useritemid, registroid);
