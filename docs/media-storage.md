# Media storage and pre-signed uploads

CafeHub stores media through a provider-independent `IMediaStorage` abstraction. `Media:Provider` selects `Local` (default, disk) or `S3` (any S3-compatible object store, including AWS S3 and SeaweedFS).

## Required environment variables

Environment variable names use `__` for the `:` configuration separator.

| Environment variable | Required when | Default | Notes |
|---|---|---|---|
| `Media__Provider` | Optional | `Local` | `Local` or `S3`; any other value stops startup. |
| `Media__MaxBytes` | Optional | `5242880` | 1024 to 20971520 bytes. Enforced at upload for Local and at confirmation for S3 pre-signed PUTs. |
| `Media__UploadUrlLifetimeSeconds` | Optional | `300` | Pre-signed upload URL lifetime, 30 to 900 seconds. |
| `Media__CleanupIntervalSeconds` | Optional | `60` | Temporary-object cleanup sweep interval, 1 to 3600 seconds. |
| `Media__Local__SigningKey` | Required for `Local` | none | Secret, at least 32 characters. Signs local upload URLs with HMAC-SHA256. |
| `Media__S3__Endpoint` | Optional for AWS, required for S3-compatible stores | none | Absolute `http` or `https` URL, for example `http://localhost:8333` or `https://s3.example.com`. |
| `Media__S3__Bucket` | Required for `S3` | none | Private bucket name. |
| `Media__S3__Region` | Required for `S3` | none | Signing region, for example `us-east-1`. |
| `Media__S3__AccessKey` | Required for `S3` | none | Secret access key id. |
| `Media__S3__SecretKey` | Required for `S3` | none | Secret access key. |
| `Media__S3__ForcePathStyle` | Optional | `false` | Set `true` for SeaweedFS, MinIO, and most S3-compatible servers. |

`Media:RootPath` is always overwritten by `Program.cs` to `<content root>/../private/media` and must not be configured. The Local provider writes temporary and final objects under that directory; keep the volume writable and backed up.

## Pre-signed upload flow

Only `BrandingImage` and `MenuImport` support pre-signed uploads. Guest payment-proof and refund-evidence flows remain multipart.

1. `POST /t/{slug}/api/v1/cafe-profile/logo/uploads` (`cafe-profile.manage`) or `POST /t/{slug}/api/v1/menu/imports/uploads` (`cafe.menu.import`) with JSON `{ "contentType": "image/png" }` returns `uploadId`, `uploadUrl`, `method: "PUT"`, required `headers`, `expiresAt`, and `maxBytes`.
2. Upload the raw bytes to `uploadUrl` with the returned `Content-Type` header. The URL only targets a server-generated temporary key (`tenants/{tenantId}/{id}`).
3. Confirm with `POST /t/{slug}/api/v1/cafe-profile/logo/uploads/{uploadId}/confirm` or `POST /t/{slug}/api/v1/menu/imports/uploads/{uploadId}/confirm`. Confirmation copies the temporary object to a new final key, validates the final copy (size, magic bytes, declared content type, SHA-256), applies it to the cafe logo or menu import session, and deletes the temporary object. Re-uploading through the still-valid URL can only change the temporary key; cleanup removes that object on the next sweep and the final file is never touched.
4. Invalid, oversized, or wrong-type objects are rejected and deleted. Expired uploads cannot be confirmed.

The Local provider serves the signed upload URL from the API itself (`PUT /t/{slug}/api/v1/media/uploads/{uploadId}/content?expires=...&signature=...`). S3 uses a standard pre-signed PUT URL.

## S3 bucket setup

Keep the bucket private. Do not enable public ACLs, and enable Block Public Access where the provider supports it. Guest media is streamed by the API after the existing tenant-scoped logo/banner checks, never fetched directly from a public bucket.

Browser uploads require CORS on the bucket because the pre-signed PUT goes directly to the object store. Allow only the real frontend origins, the `PUT` method, and the `Content-Type` header. Example AWS CLI CORS configuration (`media-cors.json`):

```json
{
  "CORSRules": [
    {
      "AllowedOrigins": ["https://cafehub-eight.vercel.app"],
      "AllowedMethods": ["PUT"],
      "AllowedHeaders": ["Content-Type"],
      "ExposeHeaders": ["ETag"],
      "MaxAgeSeconds": 3000
    }
  ]
}
```

Apply it with:

```bash
aws s3api put-bucket-cors --bucket <bucket-name> --cors-configuration file://media-cors.json
```

For non-AWS S3-compatible providers, configure the equivalent bucket CORS policy through that provider's console or API. Replace the example origin with the deployed frontend origin; never use `*` for an authenticated media bucket.
