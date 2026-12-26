-- ============================================================
-- 企业台账系统 V1 初始化脚本（内嵌资源，随程序集分发）
-- 说明：金额/面积统一 REAL 存储，业务运算在 C# 侧使用 decimal。
--       日期统一 TEXT，格式 yyyy-MM-dd（字典序 == 时间序）。
-- ============================================================

-- ---------- 楼层 ----------
-- 面积在楼层级手动填写（"模型C"：楼层总面积 = 已租 + 空置，不存总面积字段）
CREATE TABLE Floor (
    Id           INTEGER PRIMARY KEY AUTOINCREMENT,
    Name         TEXT    NOT NULL,              -- 楼层名称，自由填写
    RentedArea   REAL    NOT NULL DEFAULT 0,    -- 已租面积（㎡，手动填）
    VacantArea   REAL    NOT NULL DEFAULT 0,    -- 空置面积（㎡，手动填）
    SortOrder    INTEGER NOT NULL DEFAULT 0,
    Remark       TEXT,
    CreatedAt    TEXT    NOT NULL,              -- yyyy-MM-dd HH:mm:ss
    UpdatedAt    TEXT    NOT NULL
);
CREATE UNIQUE INDEX UX_Floor_Name ON Floor(Name);

-- ---------- 房号 ----------
-- 房号仅作标识，不带面积（面积在楼层级）
CREATE TABLE Room (
    Id           INTEGER PRIMARY KEY AUTOINCREMENT,
    FloorId      INTEGER NOT NULL REFERENCES Floor(Id),
    Name         TEXT    NOT NULL,              -- 房号，自由填写
    Remark       TEXT,
    CreatedAt    TEXT    NOT NULL,
    UpdatedAt    TEXT    NOT NULL
);
CREATE UNIQUE INDEX UX_Room_Floor_Name ON Room(FloorId, Name);
CREATE INDEX IX_Room_Floor ON Room(FloorId);

-- ---------- 企业 ----------
CREATE TABLE Enterprise (
    Id           INTEGER PRIMARY KEY AUTOINCREMENT,
    Name         TEXT    NOT NULL,              -- 企业名称
    ContactName  TEXT,                          -- 联系人
    ContactPhone TEXT,                          -- 联系电话
    LegalPerson  TEXT,                          -- 法人
    LegalPhone   TEXT,                          -- 法人电话
    SpecialNeeds TEXT,                          -- 企业特别需求（自由文本，可清空）
    Remark       TEXT,                          -- 备注
    CreatedAt    TEXT    NOT NULL,
    UpdatedAt    TEXT    NOT NULL
);
CREATE INDEX IX_Enterprise_Name ON Enterprise(Name);

-- ---------- 合同 ----------
-- 一家企业可有多份合同，每份独立一行，不累加
CREATE TABLE Contract (
    Id           INTEGER PRIMARY KEY AUTOINCREMENT,
    EnterpriseId INTEGER NOT NULL REFERENCES Enterprise(Id),
    ContractNo   TEXT,                          -- 合同编号（可选）
    StartDate    TEXT    NOT NULL,              -- 合同起始 yyyy-MM-dd
    EndDate      TEXT    NOT NULL,              -- 合同止   yyyy-MM-dd
    Deposit      REAL    NOT NULL DEFAULT 0,    -- 押金（元）
    UnitPrice    REAL,                          -- 单价（元/㎡/天）★ 仅显示参照，不参与计算
    Remark       TEXT,
    CreatedAt    TEXT    NOT NULL,
    UpdatedAt    TEXT    NOT NULL
);
CREATE INDEX IX_Contract_Enterprise ON Contract(EnterpriseId);
CREATE INDEX IX_Contract_EndDate    ON Contract(EndDate);

-- ---------- 合同-房号 关联 ----------
-- 用 IsCurrent 标志 + 部分唯一索引，保证"一个房号同一时间只能一份现行合同"
CREATE TABLE ContractRoom (
    Id           INTEGER PRIMARY KEY AUTOINCREMENT,
    ContractId   INTEGER NOT NULL REFERENCES Contract(Id) ON DELETE CASCADE,
    RoomId       INTEGER NOT NULL REFERENCES Room(Id),
    IsCurrent    INTEGER NOT NULL DEFAULT 1,    -- 1=现行，0=历史
    CreatedAt    TEXT    NOT NULL
);
CREATE INDEX IX_ContractRoom_Contract ON ContractRoom(ContractId);
CREATE INDEX IX_ContractRoom_Room     ON ContractRoom(RoomId);
-- ★ 关键约束：同一房号只能有一条 IsCurrent=1
CREATE UNIQUE INDEX UX_ContractRoom_Current
    ON ContractRoom(RoomId) WHERE IsCurrent = 1;

-- ---------- 租金段 ----------
-- ★ 方案B：租金段不存实收金额和实收日期，二者由 Payment 表聚合得出
CREATE TABLE RentSegment (
    Id           INTEGER PRIMARY KEY AUTOINCREMENT,
    ContractId   INTEGER NOT NULL REFERENCES Contract(Id) ON DELETE CASCADE,
    PeriodStart  TEXT    NOT NULL,              -- 租金段起 yyyy-MM-dd
    PeriodEnd    TEXT    NOT NULL,              -- 租金段止 yyyy-MM-dd
    DueDate      TEXT    NOT NULL,              -- 交租日期 yyyy-MM-dd
    AmountDue    REAL    NOT NULL,              -- 应收金额（元）
    Remark       TEXT,
    CreatedAt    TEXT    NOT NULL,
    UpdatedAt    TEXT    NOT NULL
);
CREATE INDEX IX_RentSegment_Contract ON RentSegment(ContractId);
CREATE INDEX IX_RentSegment_DueDate  ON RentSegment(DueDate);

-- ---------- 收款流水 ----------
-- ★ 一条租金段可对应多笔收款（分次付款 / 跨年付款）
--   年度收租总额 = Σ Payment.Amount WHERE PayDate 落在该自然年内（C# decimal 累加）
CREATE TABLE Payment (
    Id           INTEGER PRIMARY KEY AUTOINCREMENT,
    SegmentId    INTEGER NOT NULL REFERENCES RentSegment(Id) ON DELETE CASCADE,
    PayDate      TEXT    NOT NULL,              -- 收款日期 yyyy-MM-dd
    Amount       REAL    NOT NULL,              -- 收款金额（元，单笔）
    Remark       TEXT,                          -- 收款方式/备注（如"转账""现金"）
    CreatedAt    TEXT    NOT NULL
);
CREATE INDEX IX_Payment_Segment ON Payment(SegmentId);
CREATE INDEX IX_Payment_PayDate ON Payment(PayDate);

-- ---------- 走访记录 ----------
CREATE TABLE VisitRecord (
    Id           INTEGER PRIMARY KEY AUTOINCREMENT,
    EnterpriseId INTEGER NOT NULL REFERENCES Enterprise(Id) ON DELETE CASCADE,
    VisitDate    TEXT,                          -- 走访日期 yyyy-MM-dd（可空）
    Content      TEXT    NOT NULL,              -- 走访内容（自由文本）
    CreatedAt    TEXT    NOT NULL,
    UpdatedAt    TEXT    NOT NULL
);
CREATE INDEX IX_VisitRecord_Enterprise ON VisitRecord(EnterpriseId);

-- ---------- 应用设置 ----------
CREATE TABLE AppSetting (
    Key          TEXT PRIMARY KEY,
    Value        TEXT
);

-- 初始化设置
INSERT INTO AppSetting(Key, Value) VALUES ('MaxAutoBackupCount', '10');
INSERT INTO AppSetting(Key, Value) VALUES ('LogMaxTotalBytes',    '33554432');  -- 32 MB
INSERT INTO AppSetting(Key, Value) VALUES ('RemindAdvanceDays',   '30');
INSERT INTO AppSetting(Key, Value) VALUES ('DbSchemaVersion',     '1');
