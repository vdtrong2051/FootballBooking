-- FootballBooking: schema + dữ liệu mẫu, chạy được trên MySQL 8 và TiDB Cloud Starter.
-- Không chứa tài khoản hay mật khẩu; Owner được tạo từ biến SeedOwner__* khi app khởi động.
-- Không có DROP: import lại vào database đã có bảng sẽ báo lỗi thay vì xóa dữ liệu.
CREATE DATABASE IF NOT EXISTS `football_booking` DEFAULT CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci;
USE `football_booking`;
SET NAMES utf8mb4;
SET FOREIGN_KEY_CHECKS = 0;

CREATE TABLE `AspNetRoleClaims` (
  `Id` int NOT NULL AUTO_INCREMENT,
  `RoleId` char(36) NOT NULL,
  `ClaimType` longtext,
  `ClaimValue` longtext,
  PRIMARY KEY (`Id`),
  KEY `IX_AspNetRoleClaims_RoleId` (`RoleId`),
  CONSTRAINT `FK_AspNetRoleClaims_AspNetRoles_RoleId` FOREIGN KEY (`RoleId`) REFERENCES `AspNetRoles` (`Id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE `AspNetRoles` (
  `Id` char(36) NOT NULL,
  `Name` varchar(256) DEFAULT NULL,
  `NormalizedName` varchar(256) DEFAULT NULL,
  `ConcurrencyStamp` longtext,
  PRIMARY KEY (`Id`),
  UNIQUE KEY `RoleNameIndex` (`NormalizedName`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

INSERT INTO `AspNetRoles` (`Id`, `Name`, `NormalizedName`, `ConcurrencyStamp`) VALUES ('2060c7f0-19fe-42bc-8d32-5bd8c8c2e09f','Owner','OWNER','228cd01f-a802-4378-8ca6-61eb8d7402c1'),('45c057bc-4b23-48e5-b040-2012f9461a51','Staff','STAFF','a02503bb-0721-4bff-92ef-3e4da2803cb6'),('fb3b09dc-8604-41b5-be54-a3c041933dac','Customer','CUSTOMER','30104338-7a07-42df-b048-67b997062cca');
CREATE TABLE `AspNetUserClaims` (
  `Id` int NOT NULL AUTO_INCREMENT,
  `UserId` char(36) NOT NULL,
  `ClaimType` longtext,
  `ClaimValue` longtext,
  PRIMARY KEY (`Id`),
  KEY `IX_AspNetUserClaims_UserId` (`UserId`),
  CONSTRAINT `FK_AspNetUserClaims_AspNetUsers_UserId` FOREIGN KEY (`UserId`) REFERENCES `AspNetUsers` (`Id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE `AspNetUserLogins` (
  `LoginProvider` varchar(255) NOT NULL,
  `ProviderKey` varchar(255) NOT NULL,
  `ProviderDisplayName` longtext,
  `UserId` char(36) NOT NULL,
  PRIMARY KEY (`LoginProvider`,`ProviderKey`),
  KEY `IX_AspNetUserLogins_UserId` (`UserId`),
  CONSTRAINT `FK_AspNetUserLogins_AspNetUsers_UserId` FOREIGN KEY (`UserId`) REFERENCES `AspNetUsers` (`Id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE `AspNetUserRoles` (
  `UserId` char(36) NOT NULL,
  `RoleId` char(36) NOT NULL,
  PRIMARY KEY (`UserId`,`RoleId`),
  KEY `IX_AspNetUserRoles_RoleId` (`RoleId`),
  CONSTRAINT `FK_AspNetUserRoles_AspNetRoles_RoleId` FOREIGN KEY (`RoleId`) REFERENCES `AspNetRoles` (`Id`) ON DELETE CASCADE,
  CONSTRAINT `FK_AspNetUserRoles_AspNetUsers_UserId` FOREIGN KEY (`UserId`) REFERENCES `AspNetUsers` (`Id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE `AspNetUserTokens` (
  `UserId` char(36) NOT NULL,
  `LoginProvider` varchar(255) NOT NULL,
  `Name` varchar(255) NOT NULL,
  `Value` longtext,
  PRIMARY KEY (`UserId`,`LoginProvider`,`Name`),
  CONSTRAINT `FK_AspNetUserTokens_AspNetUsers_UserId` FOREIGN KEY (`UserId`) REFERENCES `AspNetUsers` (`Id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE `AspNetUsers` (
  `Id` char(36) NOT NULL,
  `FullName` varchar(120) NOT NULL,
  `AccountStatus` int NOT NULL,
  `BaseSalary` bigint NOT NULL,
  `HourlyRate` bigint NOT NULL,
  `StandardHoursPerMonth` int NOT NULL,
  `CommissionPercent` decimal(5,2) NOT NULL,
  `LastLoginAtUtc` datetime DEFAULT NULL,
  `CreatedAtUtc` datetime NOT NULL,
  `UpdatedAtUtc` datetime NOT NULL,
  `UserName` varchar(256) DEFAULT NULL,
  `NormalizedUserName` varchar(256) DEFAULT NULL,
  `Email` varchar(256) DEFAULT NULL,
  `NormalizedEmail` varchar(256) DEFAULT NULL,
  `EmailConfirmed` tinyint(1) NOT NULL,
  `PasswordHash` longtext,
  `SecurityStamp` longtext,
  `ConcurrencyStamp` longtext,
  `PhoneNumber` longtext,
  `PhoneNumberConfirmed` tinyint(1) NOT NULL,
  `TwoFactorEnabled` tinyint(1) NOT NULL,
  `LockoutEnd` datetime DEFAULT NULL,
  `LockoutEnabled` tinyint(1) NOT NULL,
  `AccessFailedCount` int NOT NULL,
  PRIMARY KEY (`Id`),
  UNIQUE KEY `UserNameIndex` (`NormalizedUserName`),
  KEY `EmailIndex` (`NormalizedEmail`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE `BookingExtraCharges` (
  `Id` char(36) NOT NULL,
  `BookingId` char(36) NOT NULL,
  `Kind` int NOT NULL,
  `FromMinute` int NOT NULL,
  `ToMinute` int NOT NULL,
  `BilledMinutes` int NOT NULL,
  `RatePerHour` bigint NOT NULL,
  `Amount` bigint NOT NULL,
  `Note` varchar(500) NOT NULL,
  `ActorUserId` char(36) NOT NULL,
  `CreatedAtUtc` datetime NOT NULL,
  PRIMARY KEY (`Id`),
  KEY `IX_BookingExtraCharges_BookingId_Kind` (`BookingId`,`Kind`),
  CONSTRAINT `FK_BookingExtraCharges_Bookings_BookingId` FOREIGN KEY (`BookingId`) REFERENCES `Bookings` (`Id`) ON DELETE RESTRICT
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE `BookingRescheduleHistory` (
  `Id` char(36) NOT NULL,
  `BookingId` char(36) NOT NULL,
  `ActorUserId` char(36) DEFAULT NULL,
  `ViaGuestOtp` tinyint(1) NOT NULL,
  `OldDate` date NOT NULL,
  `OldStartMinute` int NOT NULL,
  `OldEndMinute` int NOT NULL,
  `NewDate` date NOT NULL,
  `NewStartMinute` int NOT NULL,
  `NewEndMinute` int NOT NULL,
  `OldCourtAmount` bigint NOT NULL,
  `NewCourtAmount` bigint NOT NULL,
  `OldTotalAmount` bigint NOT NULL,
  `NewTotalAmount` bigint NOT NULL,
  `CreatedAtUtc` datetime NOT NULL,
  PRIMARY KEY (`Id`),
  KEY `IX_BookingRescheduleHistory_BookingId_CreatedAtUtc` (`BookingId`,`CreatedAtUtc`),
  CONSTRAINT `FK_BookingRescheduleHistory_Bookings_BookingId` FOREIGN KEY (`BookingId`) REFERENCES `Bookings` (`Id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE `BookingServices` (
  `Id` char(36) NOT NULL,
  `BookingId` char(36) NOT NULL,
  `ServiceId` char(36) DEFAULT NULL,
  `ServiceCodeSnapshot` varchar(30) NOT NULL,
  `ServiceNameSnapshot` varchar(120) NOT NULL,
  `UnitNameSnapshot` varchar(50) NOT NULL,
  `UnitPrice` bigint NOT NULL,
  `Quantity` int NOT NULL,
  `LineTotal` bigint NOT NULL,
  `AddedByUserId` char(36) DEFAULT NULL,
  `CreatedAtUtc` datetime NOT NULL,
  PRIMARY KEY (`Id`),
  KEY `IX_BookingServices_BookingId` (`BookingId`),
  KEY `IX_BookingServices_ServiceId` (`ServiceId`),
  CONSTRAINT `FK_BookingServices_Bookings_BookingId` FOREIGN KEY (`BookingId`) REFERENCES `Bookings` (`Id`) ON DELETE CASCADE,
  CONSTRAINT `FK_BookingServices_Services_ServiceId` FOREIGN KEY (`ServiceId`) REFERENCES `Services` (`Id`) ON DELETE SET NULL,
  CONSTRAINT `CK_BookingServices_Amounts` CHECK (((`UnitPrice` >= 0) and (`LineTotal` >= 0))),
  CONSTRAINT `CK_BookingServices_Quantity` CHECK ((`Quantity` > 0))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

INSERT INTO `BookingServices` (`Id`, `BookingId`, `ServiceId`, `ServiceCodeSnapshot`, `ServiceNameSnapshot`, `UnitNameSnapshot`, `UnitPrice`, `Quantity`, `LineTotal`, `AddedByUserId`, `CreatedAtUtc`) VALUES ('039cc655-615d-4b66-be08-382b1210c908','a663e485-d20a-4ffb-88d7-ae66edc19ce9','ac101a42-5a6e-4225-8741-d27583f9f245','BALL','Thuê bóng','quả',30000,1,30000,NULL,'2026-12-23 10:59:25'),('03bfd2de-e92b-4cdb-9e42-19e18b1835b7','9ef72847-b100-4b4e-9f93-e6b85895d0da','ac101a42-5a6e-4225-8741-d27583f9f245','BALL','Thuê bóng','quả',30000,1,30000,NULL,'2026-12-23 10:48:25'),('0a67e845-a681-4de8-b75a-207ee530e92e','aef6c42a-4f09-42e6-a818-27b7384d60ba','eb875281-da9f-4c24-a462-88e1e785088c','BIB','Áo phân đội','bộ',50000,1,50000,NULL,'2026-12-23 11:00:25'),('1bda0ba2-eec4-4d03-8cc5-f28a630c6929','ab7b2744-e9a1-45c9-ab74-c7102d5344f8','eb875281-da9f-4c24-a462-88e1e785088c','BIB','Áo phân đội','bộ',50000,1,50000,NULL,'2026-12-23 10:50:25'),('242fd378-a794-42eb-9837-bc4a4591e471','c319b565-9838-43a8-90c1-ccc5f641b635','00fe4b7d-868d-4f0a-ad6c-bac9bc6c525c','WATER','Nước suối','thùng',90000,1,90000,NULL,'2026-12-23 10:52:25'),('3ebcb536-b780-4081-8fe1-d89f91705a2b','2d84f493-855c-40f7-af01-8209302c2940','ac101a42-5a6e-4225-8741-d27583f9f245','BALL','Thuê bóng','quả',30000,1,30000,NULL,'2026-12-23 10:53:25'),('58f23009-c444-436f-a50f-dfb2744c5fef','8d5f52fc-e124-4bfd-b1d7-d2aeed98d556','eb875281-da9f-4c24-a462-88e1e785088c','BIB','Áo phân đội','bộ',50000,1,50000,NULL,'2026-12-23 10:46:25'),('618d1a0e-67d5-4833-958b-fa4569a5748c','a663e485-d20a-4ffb-88d7-ae66edc19ce9','00fe4b7d-868d-4f0a-ad6c-bac9bc6c525c','WATER','Nước suối','thùng',90000,1,90000,NULL,'2026-12-23 10:59:25'),('72841ef8-e75b-40dc-84a2-7a35347e83be','8df74fe4-5071-41ee-b08a-e5b0d0e519bf','ac101a42-5a6e-4225-8741-d27583f9f245','BALL','Thuê bóng','quả',30000,1,30000,NULL,'2026-12-23 10:44:25'),('7c149103-c224-41fd-a20c-0cd03d16abaf','c319b565-9838-43a8-90c1-ccc5f641b635','345f6f48-b5f8-4abe-b807-389a22b63112','REFEREE','Thuê trọng tài','trận',180000,1,180000,NULL,'2026-12-23 10:52:25'),('a1832cb5-5892-47a7-91a8-ff044116eb22','90d551bd-5aac-4627-8127-7dea79aeb398','eb875281-da9f-4c24-a462-88e1e785088c','BIB','Áo phân đội','bộ',50000,1,50000,NULL,'2026-12-23 10:55:25'),('a91e9ad1-1417-44de-93cc-5062eff8f1cd','6ec88d45-263f-4423-9c8c-cb2a46ffc661','ac101a42-5a6e-4225-8741-d27583f9f245','BALL','Thuê bóng','quả',30000,1,30000,NULL,'2026-12-23 10:57:25'),('af59475c-2a09-47b6-86d2-358646c30168','90d551bd-5aac-4627-8127-7dea79aeb398','345f6f48-b5f8-4abe-b807-389a22b63112','REFEREE','Thuê trọng tài','trận',180000,1,180000,NULL,'2026-12-23 10:55:25'),('bf676004-d005-4a90-b175-ae0215314d9d','ffd61561-4d03-48e2-beee-4f79c040daf9','00fe4b7d-868d-4f0a-ad6c-bac9bc6c525c','WATER','Nước suối','thùng',90000,1,90000,NULL,'2026-12-23 10:45:25'),('c4110cbf-3606-4b50-b52f-78f50d92ce09','97f6aca2-7bf0-4aa7-9a23-0f1bdd53e6e9','345f6f48-b5f8-4abe-b807-389a22b63112','REFEREE','Thuê trọng tài','trận',180000,1,180000,NULL,'2026-12-23 10:49:25'),('d03a08a0-f2fb-4e79-b964-c338fde7c143','ace065ea-3153-498c-a80a-96b382354d4c','345f6f48-b5f8-4abe-b807-389a22b63112','REFEREE','Thuê trọng tài','trận',180000,1,180000,NULL,'2026-12-23 10:58:25'),('d05daba1-78ba-4047-92ac-511afe371d47','5dd1593a-2a60-4e20-8a0e-33d64c1903cb','00fe4b7d-868d-4f0a-ad6c-bac9bc6c525c','WATER','Nước suối','thùng',90000,1,90000,NULL,'2026-12-23 10:54:25'),('d1f8d595-b933-442e-a623-5e355a4e50f7','8d5f52fc-e124-4bfd-b1d7-d2aeed98d556','345f6f48-b5f8-4abe-b807-389a22b63112','REFEREE','Thuê trọng tài','trận',180000,1,180000,NULL,'2026-12-23 10:46:25'),('eac74ecb-44f1-4f8c-b71e-3534f152c851','9ef72847-b100-4b4e-9f93-e6b85895d0da','00fe4b7d-868d-4f0a-ad6c-bac9bc6c525c','WATER','Nước suối','thùng',90000,1,90000,NULL,'2026-12-23 10:48:25');
CREATE TABLE `BookingSessions` (
  `Id` char(36) NOT NULL,
  `BookingId` char(36) NOT NULL,
  `OriginalEndMinute` int NOT NULL,
  `EffectiveEndMinute` int NOT NULL,
  `CheckedInAtUtc` datetime NOT NULL,
  `CheckedInByUserId` char(36) NOT NULL,
  `CheckedInByName` varchar(120) NOT NULL,
  `CheckedInByRole` varchar(16) NOT NULL,
  `StartedAtUtc` datetime DEFAULT NULL,
  `StartedByUserId` char(36) DEFAULT NULL,
  `StartedByName` varchar(120) DEFAULT NULL,
  `StartedByRole` varchar(16) DEFAULT NULL,
  `EndedAtUtc` datetime DEFAULT NULL,
  `EndedByUserId` char(36) DEFAULT NULL,
  `EndedByName` varchar(120) DEFAULT NULL,
  `EndedByRole` varchar(16) DEFAULT NULL,
  `OvertimeRatePerHour` bigint NOT NULL,
  `GraceMinutes` int NOT NULL,
  `BillingStepMinutes` int NOT NULL,
  `OvertimeMinutes` int NOT NULL,
  `BilledOvertimeMinutes` int NOT NULL,
  `OvertimeAmount` bigint NOT NULL,
  PRIMARY KEY (`Id`),
  UNIQUE KEY `IX_BookingSessions_BookingId` (`BookingId`),
  CONSTRAINT `FK_BookingSessions_Bookings_BookingId` FOREIGN KEY (`BookingId`) REFERENCES `Bookings` (`Id`) ON DELETE RESTRICT
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE `Bookings` (
  `Id` char(36) NOT NULL,
  `BookingCode` varchar(32) NOT NULL,
  `FieldId` char(36) NOT NULL,
  `BookingDate` date NOT NULL,
  `StartMinute` int NOT NULL,
  `EndMinute` int NOT NULL,
  `CustomerName` varchar(120) NOT NULL,
  `CustomerPhone` varchar(30) NOT NULL,
  `CustomerPhoneNormalized` varchar(30) NOT NULL,
  `CustomerEmail` varchar(180) DEFAULT NULL,
  `CustomerUserId` char(36) DEFAULT NULL,
  `CreatedByUserId` char(36) DEFAULT NULL,
  `Source` int NOT NULL,
  `Status` int NOT NULL,
  `PaymentStatus` int NOT NULL,
  `CourtAmount` bigint NOT NULL,
  `ServiceAmount` bigint NOT NULL,
  `DiscountAmount` bigint NOT NULL,
  `CancellationFeeAmount` bigint NOT NULL,
  `RefundedAmount` bigint NOT NULL,
  `TotalAmount` bigint NOT NULL,
  `PaidAmount` bigint NOT NULL,
  `PromoCodeId` char(36) DEFAULT NULL,
  `PromoCodeSnapshot` varchar(50) DEFAULT NULL,
  `ExpiresAtUtc` datetime DEFAULT NULL,
  `Note` varchar(500) DEFAULT NULL,
  `CreatedAtUtc` datetime NOT NULL,
  `UpdatedAtUtc` datetime NOT NULL,
  `CancelledAtUtc` datetime DEFAULT NULL,
  `CancellationReason` varchar(500) DEFAULT NULL,
  PRIMARY KEY (`Id`),
  UNIQUE KEY `IX_Bookings_BookingCode` (`BookingCode`),
  KEY `IX_Bookings_CustomerPhoneNormalized_BookingCode` (`CustomerPhoneNormalized`,`BookingCode`),
  KEY `IX_Bookings_FieldId_BookingDate_StartMinute_EndMinute` (`FieldId`,`BookingDate`,`StartMinute`,`EndMinute`),
  KEY `IX_Bookings_PromoCodeId` (`PromoCodeId`),
  CONSTRAINT `FK_Bookings_Fields_FieldId` FOREIGN KEY (`FieldId`) REFERENCES `Fields` (`Id`) ON DELETE RESTRICT,
  CONSTRAINT `FK_Bookings_PromoCodes_PromoCodeId` FOREIGN KEY (`PromoCodeId`) REFERENCES `PromoCodes` (`Id`) ON DELETE SET NULL,
  CONSTRAINT `CK_Bookings_Amounts` CHECK (((`CourtAmount` >= 0) and (`ServiceAmount` >= 0) and (`DiscountAmount` >= 0) and (`TotalAmount` >= 0) and (`PaidAmount` >= 0) and (`RefundedAmount` >= 0))),
  CONSTRAINT `CK_Bookings_Minutes` CHECK (((`StartMinute` >= 0) and (`StartMinute` < `EndMinute`) and (`EndMinute` <= 1440)))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

INSERT INTO `Bookings` (`Id`, `BookingCode`, `FieldId`, `BookingDate`, `StartMinute`, `EndMinute`, `CustomerName`, `CustomerPhone`, `CustomerPhoneNormalized`, `CustomerEmail`, `CustomerUserId`, `CreatedByUserId`, `Source`, `Status`, `PaymentStatus`, `CourtAmount`, `ServiceAmount`, `DiscountAmount`, `CancellationFeeAmount`, `RefundedAmount`, `TotalAmount`, `PaidAmount`, `PromoCodeId`, `PromoCodeSnapshot`, `ExpiresAtUtc`, `Note`, `CreatedAtUtc`, `UpdatedAtUtc`, `CancelledAtUtc`, `CancellationReason`) VALUES ('00c2a676-4149-4cb8-b042-a5a25bce8cbd','FB-20260723-002','b30fd43a-02ba-437f-bf39-54b62e87e7c6','2026-07-23',1140,1200,'Hoàng Gia Bảo','0908 901 234','0908901234','bao@anphu.local',NULL,NULL,5,5,3,230000,0,0,0,0,230000,230000,NULL,NULL,NULL,'Khách đến trực tiếp trong ngày.','2026-12-23 10:51:25','2026-12-23 10:51:25',NULL,NULL),('2d84f493-855c-40f7-af01-8209302c2940','FB-20260724-002','05760af8-bd4f-4791-98fb-1f455a77b073','2026-07-24',1260,1320,'Đỗ Nhật Minh','0910 123 456','0910123456','minh@anphu.local',NULL,NULL,3,5,3,250000,30000,0,0,0,280000,280000,NULL,NULL,NULL,'Khách thanh toán tiền mặt.','2026-12-23 10:53:25','2026-12-23 10:53:25',NULL,NULL),('4a6a7f0f-0a2b-4965-9421-d499079cb44a','FB-20260726-006','77126981-0b06-4279-b1e5-8edfd3e4455d','2026-07-26',1200,1320,'Phan Bảo Long','0918 901 234','0918901234','bao.long@anphu.local',NULL,NULL,1,6,1,940000,0,0,0,0,940000,0,NULL,NULL,NULL,'Khách hủy trước giờ đá vì thiếu người.','2026-12-23 11:01:25','2026-12-23 11:01:25',NULL,NULL),('5dd1593a-2a60-4e20-8a0e-33d64c1903cb','FB-20260725-001','b30fd43a-02ba-437f-bf39-54b62e87e7c6','2026-07-25',900,960,'Mai Quốc Việt','0911 234 567','0911234567','viet@anphu.local',NULL,NULL,1,5,3,280000,90000,37000,0,0,333000,333000,'b9f92447-394f-4cee-846c-ce44a733c907','GIOVANG10',NULL,'Khung giờ ban ngày cuối tuần.','2026-12-23 10:54:25','2026-12-23 10:54:25',NULL,NULL),('6b36bfdd-74ef-4cec-b2a7-9b6810a68a8b','FB-20260726-001','05760af8-bd4f-4791-98fb-1f455a77b073','2026-07-26',900,960,'Trịnh Minh Quân','0913 456 789','0913456789','quan@anphu.local',NULL,NULL,1,1,1,300000,0,0,0,0,300000,0,NULL,NULL,'2026-12-23 11:26:25','Khách vừa gửi yêu cầu, chờ ghi nhận cọc.','2026-12-23 10:56:25','2026-12-23 10:56:25',NULL,NULL),('6ec88d45-263f-4423-9c8c-cb2a46ffc661','FB-20260726-002','b30fd43a-02ba-437f-bf39-54b62e87e7c6','2026-07-26',960,1020,'Hồ Anh Tuấn','0914 567 890','0914567890','anh.tuan@anphu.local',NULL,NULL,1,2,2,280000,30000,0,0,0,310000,155000,NULL,NULL,NULL,'Đã nhận cọc, chờ khách đến sân.','2026-12-23 10:57:25','2026-12-23 10:57:25',NULL,NULL),('8d5f52fc-e124-4bfd-b1d7-d2aeed98d556','FB-20260721-001','77126981-0b06-4279-b1e5-8edfd3e4455d','2026-07-21',1080,1200,'Lê Hoàng Nam','0903 456 789','0903456789','nam@anphu.local',NULL,NULL,1,5,3,840000,230000,50000,0,0,1020000,1020000,'3d23b52d-68be-4e0a-91ce-853328d0aded','ANPHU50',NULL,'Đội khách dùng sân 7 người và thuê trọng tài.','2026-12-23 10:46:25','2026-12-23 10:46:25',NULL,NULL),('8df74fe4-5071-41ee-b08a-e5b0d0e519bf','FB-20260720-001','05760af8-bd4f-4791-98fb-1f455a77b073','2026-07-20',1080,1140,'Nguyễn Minh Tuấn','0901 234 567','0901234567','tuan@anphu.local',NULL,NULL,1,5,3,250000,30000,0,0,0,280000,280000,NULL,NULL,NULL,'Khách đặt sân đầu tuần, đã thanh toán tại quầy.','2026-12-23 10:44:25','2026-12-23 10:44:25',NULL,NULL),('90d551bd-5aac-4627-8127-7dea79aeb398','FB-20260725-002','77126981-0b06-4279-b1e5-8edfd3e4455d','2026-07-25',1080,1200,'Cao Trung Kiên','0912 345 678','0912345678','kien@anphu.local',NULL,NULL,4,5,3,940000,230000,0,0,0,1170000,1170000,NULL,NULL,NULL,'Chủ sân giữ lịch cho giải phong trào.','2026-12-23 10:55:25','2026-12-23 10:55:25',NULL,NULL),('97f6aca2-7bf0-4aa7-9a23-0f1bdd53e6e9','FB-20260722-002','77126981-0b06-4279-b1e5-8edfd3e4455d','2026-07-22',1200,1260,'Đặng Thành Long','0906 789 012','0906789012','long@anphu.local',NULL,NULL,3,5,3,420000,180000,0,0,0,600000,600000,NULL,NULL,NULL,'Thanh toán đủ bằng chuyển khoản.','2026-12-23 10:49:25','2026-12-23 10:49:25',NULL,NULL),('9ef72847-b100-4b4e-9f93-e6b85895d0da','FB-20260722-001','b30fd43a-02ba-437f-bf39-54b62e87e7c6','2026-07-22',1080,1140,'Võ Minh Đức','0905 678 901','0905678901','duc@anphu.local',NULL,NULL,1,5,3,230000,120000,0,0,0,350000,350000,NULL,NULL,NULL,'Khách đặt sân và thêm nước uống.','2026-12-23 10:48:25','2026-12-23 10:48:25',NULL,NULL),('a663e485-d20a-4ffb-88d7-ae66edc19ce9','FB-20260726-004','05760af8-bd4f-4791-98fb-1f455a77b073','2026-07-26',1080,1140,'Nguyễn Thanh Tùng','0916 789 012','0916789012','tung@anphu.local',NULL,NULL,5,4,2,300000,120000,0,0,0,420000,210000,NULL,NULL,NULL,'Khách đang sử dụng sân, còn quyết toán cuối ca.','2026-12-23 10:59:25','2026-12-23 10:59:25',NULL,NULL),('ab7b2744-e9a1-45c9-ab74-c7102d5344f8','FB-20260723-001','05760af8-bd4f-4791-98fb-1f455a77b073','2026-07-23',1080,1140,'Bùi Quang Khải','0907 890 123','0907890123','khai@anphu.local',NULL,NULL,1,5,3,250000,50000,50000,0,0,250000,250000,'3d23b52d-68be-4e0a-91ce-853328d0aded','ANPHU50',NULL,'Áp dụng khuyến mãi cho khách mới.','2026-12-23 10:50:25','2026-12-23 10:50:25',NULL,NULL),('ace065ea-3153-498c-a80a-96b382354d4c','FB-20260726-003','77126981-0b06-4279-b1e5-8edfd3e4455d','2026-07-26',1020,1140,'Dương Quốc Thắng','0915 678 901','0915678901','thang@anphu.local',NULL,NULL,3,3,2,940000,180000,0,0,0,1120000,560000,NULL,NULL,NULL,'Khách đã đến, chuẩn bị bắt đầu ca sân.','2026-12-23 10:58:25','2026-12-23 10:58:25',NULL,NULL),('aef6c42a-4f09-42e6-a818-27b7384d60ba','FB-20260726-005','b30fd43a-02ba-437f-bf39-54b62e87e7c6','2026-07-26',1140,1200,'Lê Đức Huy','0917 890 123','0917890123','duc.huy@anphu.local',NULL,NULL,4,5,3,280000,50000,0,0,0,330000,330000,NULL,NULL,NULL,'Ca sân trong ngày đã hoàn thành.','2026-12-23 11:00:25','2026-12-23 11:00:25',NULL,NULL),('be0de447-7adc-43b3-837e-1037cdb6dade','FB-20260726-008','b30fd43a-02ba-437f-bf39-54b62e87e7c6','2026-07-26',1260,1320,'Tạ Hoàng Phúc','0920 123 456','0920123456','phuc@anphu.local',NULL,NULL,1,8,1,280000,0,0,0,0,280000,0,NULL,NULL,NULL,'Yêu cầu giữ sân hết hạn do chưa thanh toán.','2026-12-23 11:03:25','2026-12-23 11:03:25',NULL,NULL),('c319b565-9838-43a8-90c1-ccc5f641b635','FB-20260724-001','77126981-0b06-4279-b1e5-8edfd3e4455d','2026-07-24',1080,1200,'Ngô Hải Đăng','0909 012 345','0909012345','dang@anphu.local',NULL,NULL,1,5,3,840000,270000,0,0,0,1110000,1110000,NULL,NULL,NULL,'Ca sân tối thứ sáu đã hoàn tất.','2026-12-23 10:52:25','2026-12-23 10:52:25',NULL,NULL),('d3eb34fb-fdfa-4cea-a0c9-07bdf525c864','FB-20260721-002','05760af8-bd4f-4791-98fb-1f455a77b073','2026-07-21',1200,1260,'Phạm Anh Khoa','0904 567 890','0904567890','khoa@anphu.local',NULL,NULL,4,5,3,250000,0,0,0,0,250000,250000,NULL,NULL,NULL,'Chủ sân tạo hộ khách gọi điện.','2026-12-23 10:47:25','2026-12-23 10:47:25',NULL,NULL),('ea7b1c66-b589-4ed8-acd7-8e7af312a63f','FB-20260726-007','05760af8-bd4f-4791-98fb-1f455a77b073','2026-07-26',1200,1260,'Vũ Khánh Linh','0919 012 345','0919012345','linh@anphu.local',NULL,NULL,3,7,1,300000,0,0,0,0,300000,0,NULL,NULL,NULL,'Khách không đến sau thời gian giữ sân.','2026-12-23 11:02:25','2026-12-23 11:02:25',NULL,NULL),('ffd61561-4d03-48e2-beee-4f79c040daf9','FB-20260720-002','b30fd43a-02ba-437f-bf39-54b62e87e7c6','2026-07-20',1140,1200,'Trần Quốc Huy','0902 345 678','0902345678','huy@anphu.local',NULL,NULL,3,5,3,230000,90000,0,0,0,320000,320000,NULL,NULL,NULL,'Nhân viên tạo hộ khách quen.','2026-12-23 10:45:25','2026-12-23 10:45:25',NULL,NULL);
CREATE TABLE `FieldBlocks` (
  `Id` char(36) NOT NULL,
  `FieldId` char(36) NOT NULL,
  `BlockDate` date NOT NULL,
  `StartMinute` int NOT NULL,
  `EndMinute` int NOT NULL,
  `BlockType` int NOT NULL,
  `Reason` varchar(500) NOT NULL,
  `CreatedByUserId` char(36) NOT NULL,
  `CreatedAtUtc` datetime NOT NULL,
  PRIMARY KEY (`Id`),
  KEY `IX_FieldBlocks_FieldId_BlockDate_StartMinute_EndMinute` (`FieldId`,`BlockDate`,`StartMinute`,`EndMinute`),
  CONSTRAINT `FK_FieldBlocks_Fields_FieldId` FOREIGN KEY (`FieldId`) REFERENCES `Fields` (`Id`) ON DELETE CASCADE,
  CONSTRAINT `CK_FieldBlocks_Minutes` CHECK (((`StartMinute` >= 0) and (`StartMinute` < `EndMinute`) and (`EndMinute` <= 1440)))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE `FieldImages` (
  `Id` char(36) NOT NULL,
  `FieldId` char(36) NOT NULL,
  `StoragePath` varchar(500) NOT NULL,
  `AltText` varchar(200) DEFAULT NULL,
  `SortOrder` int NOT NULL,
  `IsCover` tinyint(1) NOT NULL,
  `CreatedAtUtc` datetime NOT NULL,
  PRIMARY KEY (`Id`),
  KEY `IX_FieldImages_FieldId_SortOrder` (`FieldId`,`SortOrder`),
  CONSTRAINT `FK_FieldImages_Fields_FieldId` FOREIGN KEY (`FieldId`) REFERENCES `Fields` (`Id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

INSERT INTO `FieldImages` (`Id`, `FieldId`, `StoragePath`, `AltText`, `SortOrder`, `IsCover`, `CreatedAtUtc`) VALUES ('068ec940-af3c-429b-82b6-72add352a391','77126981-0b06-4279-b1e5-8edfd3e4455d','/images/fields/san-7a.svg','Ảnh minh họa Sân 7A',1,1,'2026-12-23 10:44:25'),('c3cc55f1-97cc-486c-9867-54ddc3fb81f0','b30fd43a-02ba-437f-bf39-54b62e87e7c6','/images/fields/san-5b.svg','Ảnh minh họa Sân 5B',1,1,'2026-12-23 10:44:25'),('cd89f800-db13-4eab-89ac-ab831897bb28','05760af8-bd4f-4791-98fb-1f455a77b073','/images/fields/san-5a.svg','Ảnh minh họa Sân 5A',1,1,'2026-12-23 10:44:25');
CREATE TABLE `FieldOperatingHours` (
  `Id` char(36) NOT NULL,
  `FieldId` char(36) NOT NULL,
  `DayOfWeek` int NOT NULL,
  `IsClosed` tinyint(1) NOT NULL,
  `OpenMinute` int DEFAULT NULL,
  `CloseMinute` int DEFAULT NULL,
  PRIMARY KEY (`Id`),
  UNIQUE KEY `IX_FieldOperatingHours_FieldId_DayOfWeek` (`FieldId`,`DayOfWeek`),
  CONSTRAINT `FK_FieldOperatingHours_Fields_FieldId` FOREIGN KEY (`FieldId`) REFERENCES `Fields` (`Id`) ON DELETE CASCADE,
  CONSTRAINT `CK_FieldOperatingHours_DayOfWeek` CHECK (((`DayOfWeek` >= 0) and (`DayOfWeek` <= 6))),
  CONSTRAINT `CK_FieldOperatingHours_Minutes` CHECK (((`IsClosed` = 1) or ((`OpenMinute` is not null) and (`CloseMinute` is not null) and (`OpenMinute` >= 0) and (`OpenMinute` < `CloseMinute`) and (`CloseMinute` <= 1440))))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

INSERT INTO `FieldOperatingHours` (`Id`, `FieldId`, `DayOfWeek`, `IsClosed`, `OpenMinute`, `CloseMinute`) VALUES ('192031ac-43c9-4995-b225-0586a67d99bb','b30fd43a-02ba-437f-bf39-54b62e87e7c6',1,0,360,1380),('1c3a65ec-9a7b-466a-b4fd-15015a48535d','05760af8-bd4f-4791-98fb-1f455a77b073',6,0,360,1380),('254b74e6-8ebd-4029-bba3-9766ff52899c','05760af8-bd4f-4791-98fb-1f455a77b073',5,0,360,1380),('39bdbd59-8439-45c9-a1a9-3e5cee0c05be','77126981-0b06-4279-b1e5-8edfd3e4455d',1,0,360,1380),('4aac8fee-32c8-4dc5-8d6c-c3d083a159b6','b30fd43a-02ba-437f-bf39-54b62e87e7c6',5,0,360,1380),('4efb32be-296e-4fdc-9d14-7223e3d74602','05760af8-bd4f-4791-98fb-1f455a77b073',2,0,360,1380),('51ea1023-40b9-41fc-84ce-eb6eb7eb2115','b30fd43a-02ba-437f-bf39-54b62e87e7c6',6,0,360,1380),('6e6fdd28-2cf7-4b96-91db-b73334e5b8c6','77126981-0b06-4279-b1e5-8edfd3e4455d',4,0,360,1380),('79c0f1a3-c3f5-4504-a9fb-6493b347064f','77126981-0b06-4279-b1e5-8edfd3e4455d',2,0,360,1380),('85765372-1f99-4987-8b6a-7065328ba8ba','77126981-0b06-4279-b1e5-8edfd3e4455d',5,0,360,1380),('8f305071-cd33-4ac5-a183-abef03a34b79','05760af8-bd4f-4791-98fb-1f455a77b073',0,0,360,1380),('9217a6e8-9f0e-45c7-bce9-b4d56fd4a1ba','77126981-0b06-4279-b1e5-8edfd3e4455d',0,0,360,1380),('95da5345-1197-4555-96b7-861b503f9398','b30fd43a-02ba-437f-bf39-54b62e87e7c6',2,0,360,1380),('b6e46eaa-4bf5-40bf-8332-98060a7bc321','77126981-0b06-4279-b1e5-8edfd3e4455d',6,0,360,1380),('b8a02dd5-edca-4ec5-b7dc-b616a656db33','b30fd43a-02ba-437f-bf39-54b62e87e7c6',3,0,360,1380),('b8a2adf5-b945-4ab6-b7fe-3603186df860','b30fd43a-02ba-437f-bf39-54b62e87e7c6',4,0,360,1380),('c2ac57eb-fb54-4ead-8fd4-42ae0c066571','05760af8-bd4f-4791-98fb-1f455a77b073',3,0,360,1380),('d4a550b0-21e4-4b24-8909-31ed4b2a9b9e','05760af8-bd4f-4791-98fb-1f455a77b073',1,0,360,1380),('e1254c4d-4349-40ad-a4da-3b5eef504791','77126981-0b06-4279-b1e5-8edfd3e4455d',3,0,360,1380),('e1e77572-1be1-47d6-943e-261f6612da8a','b30fd43a-02ba-437f-bf39-54b62e87e7c6',0,0,360,1380),('edb13713-81ef-4dac-a73b-4e98aef73c36','05760af8-bd4f-4791-98fb-1f455a77b073',4,0,360,1380);
CREATE TABLE `FieldZones` (
  `Id` char(36) NOT NULL,
  `Code` varchar(20) NOT NULL,
  `Name` varchar(100) NOT NULL,
  `Description` varchar(500) DEFAULT NULL,
  `SortOrder` int NOT NULL,
  `IsActive` tinyint(1) NOT NULL,
  `CreatedAtUtc` datetime NOT NULL,
  `UpdatedAtUtc` datetime NOT NULL,
  PRIMARY KEY (`Id`),
  UNIQUE KEY `IX_FieldZones_Code` (`Code`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE `Fields` (
  `Id` char(36) NOT NULL,
  `ZoneId` char(36) DEFAULT NULL,
  `Code` varchar(30) NOT NULL,
  `Name` varchar(120) NOT NULL,
  `Slug` varchar(160) NOT NULL,
  `FieldType` varchar(50) NOT NULL,
  `Capacity` int DEFAULT NULL,
  `Description` varchar(2000) DEFAULT NULL,
  `Address` varchar(300) DEFAULT NULL,
  `AmenitiesJson` json DEFAULT NULL,
  `MinimumBookingMinutes` int NOT NULL,
  `SlotStepMinutes` int NOT NULL,
  `Status` int NOT NULL,
  `CreatedAtUtc` datetime NOT NULL,
  `UpdatedAtUtc` datetime NOT NULL,
  PRIMARY KEY (`Id`),
  UNIQUE KEY `IX_Fields_Code` (`Code`),
  UNIQUE KEY `IX_Fields_Slug` (`Slug`),
  KEY `IX_Fields_ZoneId` (`ZoneId`),
  CONSTRAINT `FK_Fields_FieldZones_ZoneId` FOREIGN KEY (`ZoneId`) REFERENCES `FieldZones` (`Id`) ON DELETE RESTRICT,
  CONSTRAINT `CK_Fields_MinimumBookingMinutes_Positive` CHECK ((`MinimumBookingMinutes` > 0)),
  CONSTRAINT `CK_Fields_SlotStepMinutes_Positive` CHECK ((`SlotStepMinutes` > 0))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

INSERT INTO `Fields` (`Id`, `ZoneId`, `Code`, `Name`, `Slug`, `FieldType`, `Capacity`, `Description`, `Address`, `AmenitiesJson`, `MinimumBookingMinutes`, `SlotStepMinutes`, `Status`, `CreatedAtUtc`, `UpdatedAtUtc`) VALUES ('05760af8-bd4f-4791-98fb-1f455a77b073',NULL,'F5A','Sân 5A','san-5a','Sân 5 người',10,'Sân cỏ nhân tạo mặt êm, phù hợp đội đá phong trào sau giờ làm.','12 đường D5, Phường 25, Quận Bình Thạnh','[\"Cỏ nhân tạo\", \"Đèn LED\", \"Gửi xe miễn phí\", \"Khu vực thay đồ\"]',60,30,1,'2026-12-23 10:44:25','2026-12-23 10:44:25'),('77126981-0b06-4279-b1e5-8edfd3e4455d',NULL,'F7A','Sân 7A','san-7a','Sân 7 người',18,'Sân rộng cho đội 7 người, có đèn LED và khu vực khởi động riêng.','12 đường D5, Phường 25, Quận Bình Thạnh','[\"Cỏ nhân tạo\", \"Đèn LED\", \"Gửi xe miễn phí\", \"Khu vực thay đồ\"]',60,30,1,'2026-12-23 10:44:25','2026-12-23 10:44:25'),('b30fd43a-02ba-437f-bf39-54b62e87e7c6',NULL,'F5B','Sân 5B','san-5b','Sân 5 người',10,'Sân gần khu vực chờ, thuận tiện cho đội có trẻ em hoặc người đi cùng.','12 đường D5, Phường 25, Quận Bình Thạnh','[\"Cỏ nhân tạo\", \"Đèn LED\", \"Gửi xe miễn phí\", \"Khu vực thay đồ\"]',60,30,1,'2026-12-23 10:44:25','2026-12-23 10:44:25');
CREATE TABLE `GuestBookingOtpChallenges` (
  `BookingId` char(36) NOT NULL,
  `PhoneNormalized` varchar(30) NOT NULL,
  `ProtectedCode` varchar(1000) NOT NULL,
  `SentAtUtc` datetime NOT NULL,
  `ExpiresAtUtc` datetime NOT NULL,
  `Attempts` int NOT NULL,
  PRIMARY KEY (`BookingId`),
  CONSTRAINT `FK_GuestBookingOtpChallenges_Bookings_BookingId` FOREIGN KEY (`BookingId`) REFERENCES `Bookings` (`Id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE `PaymentAttempts` (
  `Id` char(36) NOT NULL,
  `BookingId` char(36) NOT NULL,
  `Method` int NOT NULL,
  `Amount` bigint NOT NULL,
  `RequestCode` varchar(64) NOT NULL,
  `Status` int NOT NULL,
  `ExternalReference` varchar(100) DEFAULT NULL,
  `ReportedAmount` bigint DEFAULT NULL,
  `Note` varchar(500) DEFAULT NULL,
  `VerifiedByUserId` char(36) DEFAULT NULL,
  `ExpiresAtUtc` datetime NOT NULL,
  `CreatedAtUtc` datetime NOT NULL,
  `UpdatedAtUtc` datetime NOT NULL,
  `ProcessedAtUtc` datetime DEFAULT NULL,
  PRIMARY KEY (`Id`),
  UNIQUE KEY `IX_PaymentAttempts_RequestCode` (`RequestCode`),
  UNIQUE KEY `IX_PaymentAttempts_ExternalReference` (`ExternalReference`),
  KEY `IX_PaymentAttempts_BookingId_Status` (`BookingId`,`Status`),
  KEY `IX_PaymentAttempts_CreatedAtUtc` (`CreatedAtUtc`),
  CONSTRAINT `FK_PaymentAttempts_Bookings_BookingId` FOREIGN KEY (`BookingId`) REFERENCES `Bookings` (`Id`) ON DELETE RESTRICT
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE `Payments` (
  `Id` char(36) NOT NULL,
  `BookingId` char(36) NOT NULL,
  `PaymentType` int NOT NULL,
  `Method` int NOT NULL,
  `Amount` bigint NOT NULL,
  `Status` int NOT NULL,
  `TransactionCode` varchar(100) DEFAULT NULL,
  `Note` varchar(500) DEFAULT NULL,
  `EvidencePath` varchar(500) DEFAULT NULL,
  `RecordedByUserId` char(36) DEFAULT NULL,
  `ProcessedAtUtc` datetime DEFAULT NULL,
  `CreatedAtUtc` datetime NOT NULL,
  PRIMARY KEY (`Id`),
  KEY `IX_Payments_BookingId_Status` (`BookingId`,`Status`),
  KEY `IX_Payments_CreatedAtUtc` (`CreatedAtUtc`),
  KEY `IX_Payments_TransactionCode` (`TransactionCode`),
  CONSTRAINT `FK_Payments_Bookings_BookingId` FOREIGN KEY (`BookingId`) REFERENCES `Bookings` (`Id`) ON DELETE CASCADE,
  CONSTRAINT `CK_Payments_Amount` CHECK ((`Amount` > 0))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

INSERT INTO `Payments` (`Id`, `BookingId`, `PaymentType`, `Method`, `Amount`, `Status`, `TransactionCode`, `Note`, `EvidencePath`, `RecordedByUserId`, `ProcessedAtUtc`, `CreatedAtUtc`) VALUES ('09e49927-a0fa-4af1-be8a-26d7af8fbdbc','ace065ea-3153-498c-a80a-96b382354d4c',1,1,560000,2,'GD-20260726-003','Đã ghi nhận tiền cọc.',NULL,NULL,'2026-12-23 10:58:25','2026-12-23 10:58:25'),('31ec9002-4728-425c-ae44-b70594e303b2','9ef72847-b100-4b4e-9f93-e6b85895d0da',1,2,350000,2,'GD-20260722-001','Đã thu đủ khi hoàn thành ca sân.',NULL,NULL,'2026-12-23 10:48:25','2026-12-23 10:48:25'),('33123581-5dbf-46f5-b2a0-a23e0ef5ec2c','ffd61561-4d03-48e2-beee-4f79c040daf9',1,1,320000,2,'GD-20260720-002','Đã thu đủ khi hoàn thành ca sân.',NULL,NULL,'2026-12-23 10:45:25','2026-12-23 10:45:25'),('4324d43c-ac22-430b-92d5-0199762ba69b','5dd1593a-2a60-4e20-8a0e-33d64c1903cb',1,2,333000,2,'GD-20260725-001','Đã thu đủ khi hoàn thành ca sân.',NULL,NULL,'2026-12-23 10:54:25','2026-12-23 10:54:25'),('5b57c66a-4188-4a30-8fd9-acc31089c314','aef6c42a-4f09-42e6-a818-27b7384d60ba',1,1,330000,2,'GD-20260726-005','Đã thu đủ khi hoàn thành ca sân.',NULL,NULL,'2026-12-23 11:00:25','2026-12-23 11:00:25'),('7acde42d-7fd7-4eff-a532-e8811a56883a','c319b565-9838-43a8-90c1-ccc5f641b635',1,2,1110000,2,'GD-20260724-001','Đã thu đủ khi hoàn thành ca sân.',NULL,NULL,'2026-12-23 10:52:25','2026-12-23 10:52:25'),('834d55a5-86b4-4788-a38d-642515525c70','00c2a676-4149-4cb8-b042-a5a25bce8cbd',1,1,230000,2,'GD-20260723-002','Đã thu đủ khi hoàn thành ca sân.',NULL,NULL,'2026-12-23 10:51:25','2026-12-23 10:51:25'),('97cc9788-e08b-4fc9-ad1e-750f00a2d695','6ec88d45-263f-4423-9c8c-cb2a46ffc661',1,2,155000,2,'GD-20260726-002','Đã ghi nhận tiền cọc.',NULL,NULL,'2026-12-23 10:57:25','2026-12-23 10:57:25'),('9aa39fa8-eb35-410b-932f-e410a0da23bb','97f6aca2-7bf0-4aa7-9a23-0f1bdd53e6e9',1,1,600000,2,'GD-20260722-002','Đã thu đủ khi hoàn thành ca sân.',NULL,NULL,'2026-12-23 10:49:25','2026-12-23 10:49:25'),('a6d8bcf0-3e7b-4b63-b6bf-0d620645a3a0','a663e485-d20a-4ffb-88d7-ae66edc19ce9',1,1,210000,2,'GD-20260726-004','Đã ghi nhận tiền cọc.',NULL,NULL,'2026-12-23 10:59:25','2026-12-23 10:59:25'),('a7892ec7-b592-45ac-b7c2-19eb82e606a7','ab7b2744-e9a1-45c9-ab74-c7102d5344f8',1,2,250000,2,'GD-20260723-001','Đã thu đủ khi hoàn thành ca sân.',NULL,NULL,'2026-12-23 10:50:25','2026-12-23 10:50:25'),('bd57d9d9-5be5-412a-bc50-6b57ca93e683','8d5f52fc-e124-4bfd-b1d7-d2aeed98d556',1,2,1020000,2,'GD-20260721-001','Đã thu đủ khi hoàn thành ca sân.',NULL,NULL,'2026-12-23 10:46:25','2026-12-23 10:46:25'),('c1cb9d2a-38ab-4b7d-b18d-1f6facbfb204','2d84f493-855c-40f7-af01-8209302c2940',1,1,280000,2,'GD-20260724-002','Đã thu đủ khi hoàn thành ca sân.',NULL,NULL,'2026-12-23 10:53:25','2026-12-23 10:53:25'),('d45e6f21-7991-438d-9325-786952555a30','8df74fe4-5071-41ee-b08a-e5b0d0e519bf',1,2,280000,2,'GD-20260720-001','Đã thu đủ khi hoàn thành ca sân.',NULL,NULL,'2026-12-23 10:44:25','2026-12-23 10:44:25'),('f352efe7-6eed-4778-b586-b832d8b9e91e','d3eb34fb-fdfa-4cea-a0c9-07bdf525c864',1,1,250000,2,'GD-20260721-002','Đã thu đủ khi hoàn thành ca sân.',NULL,NULL,'2026-12-23 10:47:25','2026-12-23 10:47:25'),('ff66185e-7f9b-40c7-b07d-203bae3b693b','90d551bd-5aac-4627-8127-7dea79aeb398',1,1,1170000,2,'GD-20260725-002','Đã thu đủ khi hoàn thành ca sân.',NULL,NULL,'2026-12-23 10:55:25','2026-12-23 10:55:25');
CREATE TABLE `PricingRules` (
  `Id` char(36) NOT NULL,
  `FieldId` char(36) NOT NULL,
  `Name` varchar(150) NOT NULL,
  `RuleType` int NOT NULL,
  `SpecificDate` date DEFAULT NULL,
  `DayOfWeek` int DEFAULT NULL,
  `EffectiveFrom` date NOT NULL,
  `EffectiveTo` date DEFAULT NULL,
  `StartMinute` int NOT NULL,
  `EndMinute` int NOT NULL,
  `PricePerHour` bigint NOT NULL,
  `Priority` int NOT NULL,
  `IsActive` tinyint(1) NOT NULL,
  `CreatedAtUtc` datetime NOT NULL,
  `UpdatedAtUtc` datetime NOT NULL,
  PRIMARY KEY (`Id`),
  KEY `IX_PricingRules_FieldId_DayOfWeek_StartMinute_EndMinute` (`FieldId`,`DayOfWeek`,`StartMinute`,`EndMinute`),
  KEY `IX_PricingRules_FieldId_EffectiveFrom_EffectiveTo_IsActive` (`FieldId`,`EffectiveFrom`,`EffectiveTo`,`IsActive`),
  KEY `IX_PricingRules_FieldId_SpecificDate` (`FieldId`,`SpecificDate`),
  CONSTRAINT `FK_PricingRules_Fields_FieldId` FOREIGN KEY (`FieldId`) REFERENCES `Fields` (`Id`) ON DELETE CASCADE,
  CONSTRAINT `CK_PricingRules_EffectiveTo` CHECK (((`EffectiveTo` is null) or (`EffectiveTo` >= `EffectiveFrom`))),
  CONSTRAINT `CK_PricingRules_Minutes` CHECK (((`StartMinute` >= 0) and (`StartMinute` < `EndMinute`) and (`EndMinute` <= 1440))),
  CONSTRAINT `CK_PricingRules_Price` CHECK ((`PricePerHour` >= 0))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

INSERT INTO `PricingRules` (`Id`, `FieldId`, `Name`, `RuleType`, `SpecificDate`, `DayOfWeek`, `EffectiveFrom`, `EffectiveTo`, `StartMinute`, `EndMinute`, `PricePerHour`, `Priority`, `IsActive`, `CreatedAtUtc`, `UpdatedAtUtc`) VALUES ('3cbf6fa3-e466-4541-a6cd-58ec33d5094b','05760af8-bd4f-4791-98fb-1f455a77b073','Giá cuối tuần',2,NULL,NULL,'2026-01-01',NULL,360,1380,300000,30,1,'2026-12-23 10:44:25','2026-12-23 10:44:25'),('57ec2439-b3b6-4cd5-804f-916d70411398','05760af8-bd4f-4791-98fb-1f455a77b073','Giá ban ngày',1,NULL,NULL,'2026-01-01',NULL,360,1080,200000,10,1,'2026-12-23 10:44:25','2026-12-23 10:44:25'),('597ded86-ebfd-4028-b5ae-1274ed780f08','b30fd43a-02ba-437f-bf39-54b62e87e7c6','Giá buổi tối',1,NULL,NULL,'2026-01-01',NULL,1080,1380,230000,20,1,'2026-12-23 10:44:25','2026-12-23 10:44:25'),('759cf107-11dd-44a4-bab3-647ab62ed42b','b30fd43a-02ba-437f-bf39-54b62e87e7c6','Giá ban ngày',1,NULL,NULL,'2026-01-01',NULL,360,1080,180000,10,1,'2026-12-23 10:44:25','2026-12-23 10:44:25'),('afecf9a3-cfde-4c98-adca-6b88683488e0','05760af8-bd4f-4791-98fb-1f455a77b073','Giá buổi tối',1,NULL,NULL,'2026-01-01',NULL,1080,1380,250000,20,1,'2026-12-23 10:44:25','2026-12-23 10:44:25'),('e0541a84-2ed9-46d3-a30b-dbd27d97a9a6','b30fd43a-02ba-437f-bf39-54b62e87e7c6','Giá cuối tuần',2,NULL,NULL,'2026-01-01',NULL,360,1380,280000,30,1,'2026-12-23 10:44:25','2026-12-23 10:44:25'),('e62ed41d-8d22-4773-a20b-36696764f65f','77126981-0b06-4279-b1e5-8edfd3e4455d','Giá cuối tuần',2,NULL,NULL,'2026-01-01',NULL,360,1380,470000,30,1,'2026-12-23 10:44:25','2026-12-23 10:44:25'),('f0a32390-8e29-4257-96f2-9fe56f6e18d8','77126981-0b06-4279-b1e5-8edfd3e4455d','Giá ban ngày',1,NULL,NULL,'2026-01-01',NULL,360,1080,370000,10,1,'2026-12-23 10:44:25','2026-12-23 10:44:25'),('fd758d6b-a6ae-4f87-97ce-16017712d93b','77126981-0b06-4279-b1e5-8edfd3e4455d','Giá buổi tối',1,NULL,NULL,'2026-01-01',NULL,1080,1380,420000,20,1,'2026-12-23 10:44:25','2026-12-23 10:44:25');
CREATE TABLE `PromoCodeUsages` (
  `Id` char(36) NOT NULL,
  `PromoCodeId` char(36) NOT NULL,
  `BookingId` char(36) NOT NULL,
  `CustomerPhoneNormalized` varchar(30) NOT NULL,
  `DiscountAmount` bigint NOT NULL,
  `CreatedAtUtc` datetime NOT NULL,
  PRIMARY KEY (`Id`),
  UNIQUE KEY `IX_PromoCodeUsages_BookingId` (`BookingId`),
  KEY `IX_PromoCodeUsages_PromoCodeId_CustomerPhoneNormalized` (`PromoCodeId`,`CustomerPhoneNormalized`),
  CONSTRAINT `FK_PromoCodeUsages_Bookings_BookingId` FOREIGN KEY (`BookingId`) REFERENCES `Bookings` (`Id`) ON DELETE CASCADE,
  CONSTRAINT `FK_PromoCodeUsages_PromoCodes_PromoCodeId` FOREIGN KEY (`PromoCodeId`) REFERENCES `PromoCodes` (`Id`) ON DELETE RESTRICT,
  CONSTRAINT `CK_PromoCodeUsages_DiscountAmount` CHECK ((`DiscountAmount` >= 0))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE `PromoCodes` (
  `Id` char(36) NOT NULL,
  `Code` varchar(50) NOT NULL,
  `Name` varchar(150) NOT NULL,
  `DiscountType` int NOT NULL,
  `DiscountValue` bigint NOT NULL,
  `MaximumDiscountAmount` bigint DEFAULT NULL,
  `MinimumOrderAmount` bigint NOT NULL,
  `StartsAtUtc` datetime NOT NULL,
  `EndsAtUtc` datetime NOT NULL,
  `TotalUsageLimit` int DEFAULT NULL,
  `PerPhoneUsageLimit` int DEFAULT NULL,
  `ApplicableFieldId` char(36) DEFAULT NULL,
  `ApplicableStartMinute` int DEFAULT NULL,
  `ApplicableEndMinute` int DEFAULT NULL,
  `IsActive` tinyint(1) NOT NULL,
  `CreatedAtUtc` datetime NOT NULL,
  `UpdatedAtUtc` datetime NOT NULL,
  PRIMARY KEY (`Id`),
  UNIQUE KEY `IX_PromoCodes_Code` (`Code`),
  KEY `IX_PromoCodes_IsActive_StartsAtUtc_EndsAtUtc` (`IsActive`,`StartsAtUtc`,`EndsAtUtc`),
  CONSTRAINT `CK_PromoCodes_Amounts` CHECK (((`MinimumOrderAmount` >= 0) and ((`MaximumDiscountAmount` is null) or (`MaximumDiscountAmount` >= 0)))),
  CONSTRAINT `CK_PromoCodes_DiscountValue` CHECK ((`DiscountValue` > 0))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

INSERT INTO `PromoCodes` (`Id`, `Code`, `Name`, `DiscountType`, `DiscountValue`, `MaximumDiscountAmount`, `MinimumOrderAmount`, `StartsAtUtc`, `EndsAtUtc`, `TotalUsageLimit`, `PerPhoneUsageLimit`, `ApplicableFieldId`, `ApplicableStartMinute`, `ApplicableEndMinute`, `IsActive`, `CreatedAtUtc`, `UpdatedAtUtc`) VALUES ('3d23b52d-68be-4e0a-91ce-853328d0aded','ANPHU50','Giảm 50.000 ₫ cho khách đặt sân mới',2,50000,NULL,300000,'2026-11-23 10:44:25','2027-06-23 10:44:25',200,1,NULL,NULL,NULL,1,'2026-12-23 10:44:25','2026-12-23 10:44:25'),('b9f92447-394f-4cee-846c-ce44a733c907','GIOVANG10','Giảm 10% cho khung giờ ban ngày',1,1000,80000,250000,'2026-11-23 10:44:25','2027-03-23 10:44:25',100,2,NULL,360,1080,1,'2026-12-23 10:44:25','2026-12-23 10:44:25');
CREATE TABLE `RecurringBookingOccurrences` (
  `Id` char(36) NOT NULL,
  `SeriesId` char(36) NOT NULL,
  `BookingDate` date NOT NULL,
  `BookingId` char(36) DEFAULT NULL,
  `FailureReason` varchar(300) DEFAULT NULL,
  `CreatedAtUtc` datetime NOT NULL,
  PRIMARY KEY (`Id`),
  UNIQUE KEY `IX_RecurringBookingOccurrences_SeriesId_BookingDate` (`SeriesId`,`BookingDate`),
  UNIQUE KEY `IX_RecurringBookingOccurrences_BookingId` (`BookingId`),
  CONSTRAINT `FK_RecurringBookingOccurrences_Bookings_BookingId` FOREIGN KEY (`BookingId`) REFERENCES `Bookings` (`Id`) ON DELETE RESTRICT,
  CONSTRAINT `FK_RecurringBookingOccurrences_RecurringBookingSeries_SeriesId` FOREIGN KEY (`SeriesId`) REFERENCES `RecurringBookingSeries` (`Id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE `RecurringBookingSeries` (
  `Id` char(36) NOT NULL,
  `CustomerUserId` char(36) NOT NULL,
  `FieldId` char(36) NOT NULL,
  `FirstDate` date NOT NULL,
  `StartMinute` int NOT NULL,
  `DurationMinutes` int NOT NULL,
  `Weeks` int NOT NULL,
  `CreatedAtUtc` datetime NOT NULL,
  PRIMARY KEY (`Id`),
  KEY `IX_RecurringBookingSeries_CustomerUserId_CreatedAtUtc` (`CustomerUserId`,`CreatedAtUtc`),
  KEY `IX_RecurringBookingSeries_FieldId` (`FieldId`),
  CONSTRAINT `FK_RecurringBookingSeries_Fields_FieldId` FOREIGN KEY (`FieldId`) REFERENCES `Fields` (`Id`) ON DELETE RESTRICT
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE `Services` (
  `Id` char(36) NOT NULL,
  `Code` varchar(30) NOT NULL,
  `Name` varchar(120) NOT NULL,
  `Description` varchar(1000) DEFAULT NULL,
  `UnitName` varchar(50) NOT NULL,
  `UnitPrice` bigint NOT NULL,
  `IsQuantityTracked` tinyint(1) NOT NULL,
  `AvailableQuantity` int DEFAULT NULL,
  `IsActive` tinyint(1) NOT NULL,
  `SortOrder` int NOT NULL,
  `CreatedAtUtc` datetime NOT NULL,
  `UpdatedAtUtc` datetime NOT NULL,
  PRIMARY KEY (`Id`),
  UNIQUE KEY `IX_Services_Code` (`Code`),
  KEY `IX_Services_IsActive_SortOrder` (`IsActive`,`SortOrder`),
  CONSTRAINT `CK_Services_AvailableQuantity` CHECK (((`AvailableQuantity` is null) or (`AvailableQuantity` >= 0))),
  CONSTRAINT `CK_Services_UnitPrice` CHECK ((`UnitPrice` >= 0))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

INSERT INTO `Services` (`Id`, `Code`, `Name`, `Description`, `UnitName`, `UnitPrice`, `IsQuantityTracked`, `AvailableQuantity`, `IsActive`, `SortOrder`, `CreatedAtUtc`, `UpdatedAtUtc`) VALUES ('00fe4b7d-868d-4f0a-ad6c-bac9bc6c525c','WATER','Nước suối','Thùng 24 chai nước suối dùng trong trận.','thùng',90000,1,30,1,30,'2026-12-23 10:44:25','2026-12-23 10:44:25'),('345f6f48-b5f8-4abe-b807-389a22b63112','REFEREE','Thuê trọng tài','Trọng tài điều hành trận theo khung giờ đặt sân.','trận',180000,0,NULL,1,40,'2026-12-23 10:44:25','2026-12-23 10:44:25'),('ac101a42-5a6e-4225-8741-d27583f9f245','BALL','Thuê bóng','Bóng thi đấu size 5 đã bơm sẵn.','quả',30000,1,20,1,10,'2026-12-23 10:44:25','2026-12-23 10:44:25'),('eb875281-da9f-4c24-a462-88e1e785088c','BIB','Áo phân đội','Áo bib hai màu cho đội chưa chuẩn bị đồng phục.','bộ',50000,1,12,1,20,'2026-12-23 10:44:25','2026-12-23 10:44:25');

SET FOREIGN_KEY_CHECKS = 1;
