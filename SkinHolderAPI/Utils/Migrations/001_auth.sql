-- Precondición: resolver cualquier duplicado antes de crear el índice.
-- SELECT username, COUNT(*) FROM users GROUP BY username HAVING COUNT(*) > 1;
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
