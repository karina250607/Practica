-- Схема АИС автосалона по EER. Существующие таблицы и записи не изменяются.
CREATE TABLE IF NOT EXISTS `Suppliers` (
  `idSupplier` INT NOT NULL AUTO_INCREMENT,
  `company_name` VARCHAR(45) NOT NULL,
  `phone` VARCHAR(45) NOT NULL,
  PRIMARY KEY (`idSupplier`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE IF NOT EXISTS `Clients` (
  `idClient` INT NOT NULL AUTO_INCREMENT,
  `full_name` VARCHAR(45) NOT NULL,
  `passport` VARCHAR(45) NOT NULL,
  `phone` VARCHAR(45) NOT NULL,
  PRIMARY KEY (`idClient`), UNIQUE KEY `uq_client_passport` (`passport`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE IF NOT EXISTS `Role` (
  `idRole` INT NOT NULL AUTO_INCREMENT,
  `role_name` VARCHAR(45) NOT NULL,
  PRIMARY KEY (`idRole`), UNIQUE KEY `uq_role_name` (`role_name`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE IF NOT EXISTS `Employees` (
  `idEmployee` INT NOT NULL AUTO_INCREMENT,
  `full_name` VARCHAR(45) NULL,
  `login` VARCHAR(45) NOT NULL,
  `post` VARCHAR(45) NOT NULL,
  `Role_idRole` INT NOT NULL,
  PRIMARY KEY (`idEmployee`), UNIQUE KEY `uq_employee_login` (`login`),
  CONSTRAINT `fk_employee_role` FOREIGN KEY (`Role_idRole`) REFERENCES `Role` (`idRole`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE IF NOT EXISTS `Models` (
  `idModel` INT NOT NULL AUTO_INCREMENT,
  `brand` VARCHAR(45) NOT NULL,
  `model` VARCHAR(45) NOT NULL,
  PRIMARY KEY (`idModel`), UNIQUE KEY `uq_model` (`brand`, `model`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE IF NOT EXISTS `Deliveries` (
  `idDeliveries` INT NOT NULL AUTO_INCREMENT,
  `delivery` VARCHAR(45) NOT NULL,
  `price` DECIMAL(10,2) NOT NULL,
  `Suppliers_idSupplier` INT NOT NULL,
  PRIMARY KEY (`idDeliveries`),
  CONSTRAINT `fk_delivery_supplier` FOREIGN KEY (`Suppliers_idSupplier`) REFERENCES `Suppliers` (`idSupplier`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE IF NOT EXISTS `Orders` (
  `idOrders` INT NOT NULL AUTO_INCREMENT,
  `sale_date` DATE NOT NULL,
  `final_price` DECIMAL(10,2) NOT NULL,
  `Employees_idEmployee` INT NOT NULL,
  `Clients_idClient` INT NOT NULL,
  PRIMARY KEY (`idOrders`),
  CONSTRAINT `fk_order_employee` FOREIGN KEY (`Employees_idEmployee`) REFERENCES `Employees` (`idEmployee`),
  CONSTRAINT `fk_order_client` FOREIGN KEY (`Clients_idClient`) REFERENCES `Clients` (`idClient`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE IF NOT EXISTS `Cars` (
  `idCar` INT NOT NULL AUTO_INCREMENT,
  `vin-code` VARCHAR(45) NOT NULL,
  `color` VARCHAR(45) NOT NULL,
  `price` DECIMAL(10,2) NOT NULL,
  `status` VARCHAR(45) NOT NULL DEFAULT 'В наличии',
  `Models_idModel` INT NOT NULL,
  `Deliveries_idDeliveries` INT NOT NULL,
  `Orders_idOrders` INT NULL,
  PRIMARY KEY (`idCar`), UNIQUE KEY `uq_car_vin` (`vin-code`),
  CONSTRAINT `fk_car_model` FOREIGN KEY (`Models_idModel`) REFERENCES `Models` (`idModel`),
  CONSTRAINT `fk_car_delivery` FOREIGN KEY (`Deliveries_idDeliveries`) REFERENCES `Deliveries` (`idDeliveries`),
  CONSTRAINT `fk_car_order` FOREIGN KEY (`Orders_idOrders`) REFERENCES `Orders` (`idOrders`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

-- Учетные записи для входа в программу (в EER не предусмотрены): пароль хранится только как хэш.
CREATE TABLE IF NOT EXISTS `UserAccounts` (
  `idAccount` INT NOT NULL AUTO_INCREMENT,
  `Employees_idEmployee` INT NOT NULL,
  `password_hash` VARCHAR(200) NOT NULL,
  `failed_attempts` INT NOT NULL DEFAULT 0,
  `locked_until` DATETIME NULL,
  `created_at` DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
  PRIMARY KEY (`idAccount`), UNIQUE KEY `uq_account_employee` (`Employees_idEmployee`),
  CONSTRAINT `fk_account_employee` FOREIGN KEY (`Employees_idEmployee`) REFERENCES `Employees` (`idEmployee`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

-- Фото автомобилей (в EER не предусмотрены): одно фото на автомобиль, удаляется вместе с автомобилем.
CREATE TABLE IF NOT EXISTS `CarPhotos` (
  `Cars_idCar` INT NOT NULL,
  `photo` LONGBLOB NOT NULL,
  PRIMARY KEY (`Cars_idCar`),
  CONSTRAINT `fk_photo_car` FOREIGN KEY (`Cars_idCar`) REFERENCES `Cars` (`idCar`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

INSERT INTO `Role` (`role_name`) SELECT 'Администратор' FROM DUAL WHERE NOT EXISTS (SELECT 1 FROM `Role` WHERE `role_name`='Администратор');
INSERT INTO `Role` (`role_name`) SELECT 'Продавец' FROM DUAL WHERE NOT EXISTS (SELECT 1 FROM `Role` WHERE `role_name`='Продавец');
INSERT INTO `Role` (`role_name`) SELECT 'Товаровед' FROM DUAL WHERE NOT EXISTS (SELECT 1 FROM `Role` WHERE `role_name`='Товаровед');
