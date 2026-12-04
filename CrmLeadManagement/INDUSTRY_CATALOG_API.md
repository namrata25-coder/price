# Industry Catalog API

The Industry Management page (`/Industry`) stores three kinds of items inside each industry category:

| Kind | Form on the page | Endpoint group |
|---|---|---|
| Product | Add Product | `products` |
| Service | Add Service | `services` |
| Custom Software | Add Custom Software | `custom-software` |

The same endpoints exist on two base routes. Both run the same code.

| | Base route | JSON keys | Auth |
|---|---|---|---|
| Web | `/api/industry-catalog` | PascalCase (`Success`, `Data`) | Login cookie + header `RequestVerificationToken`, or Bearer token |
| App | `/api/v1/app/industry-catalog` | camelCase (`success`, `data`) | `Authorization: Bearer {token}` from `POST /api/v1/app/auth/login` |

The older demo-link APIs (`/api/industry`, `/api/v1/app/industry`) are unchanged.

## Endpoints

| Method | Path | What it does |
|---|---|---|
| GET | `meta` | Type lists (product types, service types, software categories, pricing types, deployment and license types), statuses, icons, permissions |
| GET | `categories` | All categories with counts (`ItemCount`, `ProductCount`, `ServiceCount`, `CustomSoftwareCount`) |
| GET | `categories/{id}` | One category |
| POST | `categories` | Create category (multipart or JSON) |
| PUT | `categories/{id}` | Update category (multipart or JSON) |
| DELETE | `categories/{id}` | Delete category **and all its items** |
| GET | `items?categoryId=&kind=&search=&type=&status=` | Products, services and custom software together. `kind` = `Product`, `Service` or `CustomSoftware` |
| GET | `items/{id}` | One item of any kind |
| GET | `products?categoryId=&search=&type=&status=` | Products only |
| GET | `products/{id}` | One product |
| POST | `products` | Create product (multipart or JSON) |
| PUT | `products/{id}` | Update product (multipart or JSON) |
| DELETE | `products/{id}` | Delete product |
| GET / POST / PUT / DELETE | `services`, `services/{id}` | Same as products, for services |
| GET / POST / PUT / DELETE | `custom-software`, `custom-software/{id}` | Same as products, for custom software |

## Request formats (POST and PUT)

- `multipart/form-data`: send fields as form fields; image file in `Image`.
- `application/json`: send fields as JSON; image as base64 in `ImageBase64` (a data URL like `data:image/png;base64,...`, or raw base64 together with `ImageFileName`, e.g. `photo.jpg`).
- Images: JPG, PNG or WEBP, up to 5 MB. `RemoveImage: true` removes the current image on update. A PUT without a new image keeps the old one.
- Extra fields: `CustomFields` as a JSON array `[{"Label":"Hosting","Value":"AWS"}]`, or the same array as a string in `CustomFieldsJson` (useful in multipart).
- `Status`: `Active`, `Inactive` or `Draft` (default `Active`).
- Line lists (features, modules, deliverables): one item per line. Comma lists (technologies, platforms, integrations): separated by commas.

### Category fields
`Name`*, `Icon` (Bootstrap icon name, e.g. `hospital`), `ShortDescription`, `FullDescription`, `IsActive`, `SortOrder`, `Image` / `ImageBase64`, `RemoveImage`

### Fields shared by all items
`IndustryCategoryId`*, `Name`*, `ShortDescription`, `FullDescription`, `Features`, `Technologies`, `PricingType`, `PricingDetails`, `Status`, `CustomFields`, `Image` / `ImageBase64`, `RemoveImage`

### Product fields
`ProductType`*, `Modules`, `Platforms`, `DemoUrl`, `LiveUrl`, `DevelopmentPrice`, `MonthlyMaintenancePrice`, `YearlyMaintenancePrice`

### Service fields
`ServiceType`*, `Deliverables` (scope of work), `DeliveryTime`, `RevisionsIncluded`, `SupportPeriod`, `StartingPrice`, `HourlyRate`, `MonthlyPrice`, `PortfolioUrl`

### Custom Software fields
`SoftwareCategory`*, `Modules`, `DeploymentType`, `Platforms`, `UserLimit`, `Integrations`, `DevelopmentTimeline`, `DevelopmentPrice`, `MonthlyMaintenancePrice`, `YearlyMaintenancePrice`, `LicenseType`, `DemoUrl`, `LiveUrl`

\* required

## Examples (App API)

Create a service with JSON:

```http
POST /api/v1/app/industry-catalog/services
Authorization: Bearer {token}
Content-Type: application/json

{
  "industryCategoryId": 1,
  "name": "Hospital SEO Service",
  "serviceType": "SEO & Digital Marketing",
  "deliverables": "Keyword research\nOn-page SEO\nMonthly report",
  "deliveryTime": "3 Months",
  "revisionsIncluded": 2,
  "monthlyPrice": 12000,
  "pricingType": "Monthly Retainer",
  "customFields": [{ "label": "Ad budget", "value": "Paid by client" }]
}
```

Create custom software with multipart:

```bash
curl -X POST https://your-site/api/v1/app/industry-catalog/custom-software \
  -H "Authorization: Bearer {token}" \
  -F "IndustryCategoryId=1" -F "Name=Multi-branch HMS" -F "SoftwareCategory=Hospital Management" \
  -F "Modules=OPD
IPD
Pharmacy" -F "DeploymentType=Hybrid" -F "DevelopmentPrice=800000" -F "Image=@hms.png"
```

Success response (App API):

```json
{ "success": true, "message": "Service 'Hospital SEO Service' added to Hospital.", "data": { "id": 54, "kind": "Service", "...": "..." } }
```

Validation error (HTTP 400):

```json
{ "success": false, "message": "Service name is required.", "errors": { "name": "Service name is required.", "serviceType": "Service type is required." } }
```
