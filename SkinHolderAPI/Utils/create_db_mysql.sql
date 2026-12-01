DROP DATABASE IF EXISTS SkinHolderLog;

CREATE DATABASE SkinHolderLog CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci;

USE SkinHolderLog;

CREATE TABLE users (
    userid INTEGER PRIMARY KEY AUTO_INCREMENT,
    username VARCHAR(30) NOT NULL
) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci;

CREATE TABLE logtype (
    logtypeid INTEGER PRIMARY KEY AUTO_INCREMENT,
    typename VARCHAR(7) NOT NULL
) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci;

CREATE TABLE logplace (
    logplaceid INTEGER PRIMARY KEY AUTO_INCREMENT,
    placename VARCHAR(7) NOT NULL
) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci;

CREATE TABLE logger (
    loggerid BIGINT PRIMARY KEY AUTO_INCREMENT,
    logdescription VARCHAR(5000) NOT NULL,
    logdatetime DATETIME NOT NULL,
    logtypeid INTEGER NOT NULL,
    logplaceid INTEGER NOT NULL,
    userid INTEGER NOT NULL,
    CONSTRAINT fk_logtypeid_logtype FOREIGN KEY (logtypeid) REFERENCES logtype(logtypeid),
    CONSTRAINT fk_logplaceid_logplace FOREIGN KEY (logplaceid) REFERENCES logplace(logplaceid),
    CONSTRAINT fk_userid_logger FOREIGN KEY (userid) REFERENCES users(userid)
) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci;

INSERT INTO logtype (typename) VALUES
    ('INFO'),
    ('WARNING'),
    ('ERROR');

INSERT INTO logplace (placename) VALUES
    ('WPF'),
    ('ANDROID'),
    ('API');

DROP DATABASE IF EXISTS SkinHolderDB;

CREATE DATABASE SkinHolderDB CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci;
USE SkinHolderDB;

CREATE TABLE users (
    userid INTEGER PRIMARY KEY AUTO_INCREMENT,
    username VARCHAR(30) NOT NULL,
    passwordhash VARCHAR(128) NOT NULL,
    isactive BOOLEAN NOT NULL DEFAULT TRUE,
    isbanned BOOLEAN NOT NULL DEFAULT FALSE,
    createdat DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP
) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci;

CREATE UNIQUE INDEX ux_users_username ON users (username);

CREATE TABLE sessions (
    sessionid BIGINT PRIMARY KEY AUTO_INCREMENT,
    publicid CHAR(36) NOT NULL UNIQUE,
    userid INTEGER NOT NULL,
    client VARCHAR(10) NOT NULL,
    devicename VARCHAR(100) NULL,
    ipaddress VARCHAR(45) NOT NULL,
    useragent VARCHAR(512) NULL,
    refreshtokenhash BINARY(32) NOT NULL,
    createdat DATETIME NOT NULL,
    lastusedat DATETIME NOT NULL,
    expiresat DATETIME NOT NULL,
    absoluteexpiresat DATETIME NOT NULL,
    revokedat DATETIME NULL,
    revokereason VARCHAR(20) NULL,
    INDEX (userid, revokedat, expiresat),
    CONSTRAINT fk_userid_sessions FOREIGN KEY (userid)
        REFERENCES users (userid) ON DELETE CASCADE
) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci;

CREATE TABLE loginlockouts (
    username VARCHAR(30) PRIMARY KEY,
    failedattempts INTEGER NOT NULL,
    lockeduntil DATETIME NULL,
    lastfailureat DATETIME NOT NULL
) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci;

CREATE TABLE items (
    itemid INTEGER PRIMARY KEY AUTO_INCREMENT,
    nombre VARCHAR(100) NOT NULL,
    hashnamesteam VARCHAR(300) NOT NULL,
    gamerpaynombre VARCHAR(300) NOT NULL
) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci;

CREATE TABLE useritems (
    useritemid BIGINT PRIMARY KEY AUTO_INCREMENT,
    cantidad INTEGER NOT NULL,
    preciomediocompra DECIMAL(10, 2) NOT NULL,
    itemid INTEGER NOT NULL,
    userid INTEGER NOT NULL,
    INDEX ix_useritems_userid_itemid (userid, itemid),
    CONSTRAINT fk_itemid_useritems FOREIGN KEY (itemid) REFERENCES items(itemid),
    CONSTRAINT fk_userid_useritems FOREIGN KEY (userid) REFERENCES users(userid)
) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci;

CREATE TABLE registros (
    registroid BIGINT PRIMARY KEY AUTO_INCREMENT,
    fechahora DATETIME NOT NULL,
    totalsteam DECIMAL(10, 2) NOT NULL,
    totalgamerpay DECIMAL(10, 2) NOT NULL,
    totalcsfloat DECIMAL(10, 2) NOT NULL,
    userid INTEGER NOT NULL,
    INDEX ix_registros_userid_fechahora_registroid (userid, fechahora, registroid),
    CONSTRAINT fk_userid_registros FOREIGN KEY (userid) REFERENCES users(userid)
) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci;

CREATE TABLE itemprecio (
    itemprecioid BIGINT PRIMARY KEY AUTO_INCREMENT,
    preciosteam DECIMAL(10, 2) NOT NULL,
    preciogamerpay DECIMAL(10, 2) NOT NULL,
    preciocsfloat DECIMAL(10, 2) NOT NULL,
    useritemid BIGINT NOT NULL,
    registroid BIGINT NOT NULL,
    INDEX ix_itemprecio_registroid_useritemid (registroid, useritemid),
    INDEX ix_itemprecio_useritemid_registroid (useritemid, registroid),
    CONSTRAINT fk_useritemid_itemprecio FOREIGN KEY (useritemid) REFERENCES useritems(useritemid),
    CONSTRAINT fk_registroid_itemprecio FOREIGN KEY (registroid) REFERENCES registros(registroid)
) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci;

USE SkinHolderLog;

DELIMITER $$

CREATE PROCEDURE deletelogsantiguos()
BEGIN
    DELETE FROM logger WHERE logdatetime < DATE_SUB(CURDATE(), INTERVAL 6 MONTH);
END $$

DELIMITER ;
