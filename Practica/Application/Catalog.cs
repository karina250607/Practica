using System.Collections.Generic;
using System.Linq;

namespace Practica
{
    public enum FieldKind { Text, Money, Lookup, Choice }

    public sealed class FieldSpec
    {
        public string Column { get; }
        public string Caption { get; }
        public FieldKind Kind { get; }
        public string LookupSql { get; }
        public string[] Choices { get; }
        public FieldSpec(string column, string caption, FieldKind kind = FieldKind.Text,

            string lookupSql = null, params string[] choices)

        { Column = column; Caption = caption; Kind = kind; LookupSql = lookupSql; Choices = choices; }
    }

    public sealed class TableSpec
    {
        public string Table { get; }
        public string Key { get; }

        public string Caption { get; }
        public string Hint { get; }
        public string SelectSql { get; }
        public FieldSpec[] Fields { get; }
        public Dictionary<string, string> Headers { get; }
        public TableSpec(string table, string key, string caption, string hint, string select, params FieldSpec[] fields)
        {
            Table = table; Key = key; Caption = caption; Hint = hint; SelectSql = select; Fields = fields;
            Headers = fields.Where(f => f.Kind != FieldKind.Lookup).ToDictionary(f => f.Column, f => f.Caption);
            Headers["id"] = "№";
        }
    }

    public static class Catalog
    {
        public const string Available = "В наличии";
        public const string Reserved = "Резерв";
        public const string Sold = "Продан";
        public const decimal MaxMoney = 99999999.99m;
        public const string ModelLookup = "SELECT idModel AS id, CONCAT(brand, ' ', model) AS title FROM Models ORDER BY brand, model";
        public const string SupplierLookup = "SELECT idSupplier AS id, company_name AS title FROM Suppliers ORDER BY company_name";
        public const string DeliveryLookup = "SELECT idDeliveries AS id, delivery AS title FROM Deliveries ORDER BY idDeliveries DESC";
        public const string RoleLookup = "SELECT idRole AS id, role_name AS title FROM Role ORDER BY role_name";
        public const string ClientLookup = "SELECT idClient AS id, CONCAT(full_name, ' • ', phone, ' • №', idClient) AS title FROM Clients ORDER BY full_name";
        public const string SaleClientLookup = "SELECT idClient AS id, full_name, CONCAT(full_name, ' • №', idClient) AS title FROM Clients ORDER BY full_name";
        public const string EmployeeLookup = "SELECT idEmployee AS id, CONCAT(COALESCE(NULLIF(full_name, ''), login), ' • ', post, ' • ', login) AS title FROM Employees ORDER BY full_name, login";

        public static readonly TableSpec Cars = new TableSpec("Cars", "idCar", "Автомобили",
            "Автомобили на складе и проданные. Статус «Продан» устанавливается только при оформлении заказа.",
            "SELECT c.idCar AS id, c.`vin-code`, c.color, c.price, c.status, c.Models_idModel, c.Deliveries_idDeliveries, " +
            "c.Orders_idOrders, m.brand AS model_idBrand, m.model AS model_idName, CONCAT(m.brand, ' ', m.model) AS `Модель`, " +
            "d.delivery AS `Поставка`, c.Orders_idOrders AS `Заказ №` " +
            "FROM Cars c JOIN Models m ON m.idModel=c.Models_idModel JOIN Deliveries d ON d.idDeliveries=c.Deliveries_idDeliveries ORDER BY c.idCar DESC",
            new FieldSpec("vin-code", "VIN (17 символов)"), new FieldSpec("color", "Цвет"),
            new FieldSpec("price", "Цена, ₽", FieldKind.Money),
            new FieldSpec("status", "Статус", FieldKind.Choice, null, Available, Reserved),
            new FieldSpec("Models_idModel", "Модель", FieldKind.Lookup, ModelLookup),
            new FieldSpec("Deliveries_idDeliveries", "Поставка", FieldKind.Lookup, DeliveryLookup));

        public static readonly TableSpec Clients = new TableSpec("Clients", "idClient", "Клиенты",
            "Карточки покупателей. Паспортные данные используются при печати документа по заказу.",
            "SELECT idClient AS id, full_name, passport, phone FROM Clients ORDER BY full_name",
            new FieldSpec("full_name", "ФИО"), new FieldSpec("passport", "Паспорт"), new FieldSpec("phone", "Телефон"));

        public static readonly TableSpec Deliveries = new TableSpec("Deliveries", "idDeliveries", "Поставки",
            "Укажите номер или дату поставки, ее общую закупочную стоимость и поставщика.",
            "SELECT d.idDeliveries AS id, d.delivery, d.price, d.Suppliers_idSupplier, s.company_name AS `Поставщик` " +
            "FROM Deliveries d JOIN Suppliers s ON s.idSupplier=d.Suppliers_idSupplier ORDER BY d.idDeliveries DESC",
            new FieldSpec("delivery", "Номер / дата поставки"), new FieldSpec("price", "Стоимость поставки, ₽", FieldKind.Money),
            new FieldSpec("Suppliers_idSupplier", "Поставщик", FieldKind.Lookup, SupplierLookup));

        public static readonly TableSpec Suppliers = new TableSpec("Suppliers", "idSupplier", "Поставщики",
            "Компании, поставляющие автомобили в автосалон.",
            "SELECT idSupplier AS id, company_name, phone FROM Suppliers ORDER BY company_name",
            new FieldSpec("company_name", "Название компании"), new FieldSpec("phone", "Телефон"));

        public static readonly TableSpec Models = new TableSpec("Models", "idModel", "Модели",
            "Справочник марок и моделей. Создайте модель перед добавлением автомобиля.",
            "SELECT idModel AS id, brand, model FROM Models ORDER BY brand, model",
            new FieldSpec("brand", "Марка"), new FieldSpec("model", "Модель"));

        public static readonly TableSpec Employees = new TableSpec("Employees", "idEmployee", "Учет сотрудников",
            "Учетные записи сотрудников и роли для входа в программу.",
            "SELECT e.idEmployee AS id, e.full_name, e.login, e.post, e.Role_idRole, r.role_name AS `Роль` " +
            "FROM Employees e JOIN Role r ON r.idRole=e.Role_idRole ORDER BY e.full_name, e.login",
            new FieldSpec("full_name", "ФИО"), new FieldSpec("login", "Логин"), new FieldSpec("post", "Должность"),
            new FieldSpec("Role_idRole", "Роль", FieldKind.Lookup, RoleLookup));

        public static readonly TableSpec Roles = new TableSpec("Role", "idRole", "Роли",
            "Например: администратор, продавец, товаровед. Пароли сотрудников в EER не предусмотрены.",
            "SELECT idRole AS id, role_name FROM Role ORDER BY role_name", new FieldSpec("role_name", "Название роли"));

        public static readonly TableSpec[] All = { Cars, Clients, Deliveries, Suppliers, Models, Employees, Roles };
    }
}
