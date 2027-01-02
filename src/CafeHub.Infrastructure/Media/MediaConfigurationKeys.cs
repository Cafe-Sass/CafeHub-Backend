namespace CafeHub.Infrastructure.Media
{
    public static class MediaConfigurationKeys
    {
        public const string SectionName = "Media";
        public const string RootPathKey = "RootPath";
        public const string MaxBytesKey = "MaxBytes";
        public const string ProviderKey = "Provider";
        public const string UploadUrlLifetimeSecondsKey = "UploadUrlLifetimeSeconds";
        public const string CleanupIntervalSecondsKey = "CleanupIntervalSeconds";
        public const string LocalSectionName = "Local";
        public const string LocalSigningKeyKey = "SigningKey";
        public const string S3SectionName = "S3";
        public const string S3EndpointKey = "Endpoint";
        public const string S3BucketKey = "Bucket";
        public const string S3RegionKey = "Region";
        public const string S3AccessKeyKey = "AccessKey";
        public const string S3SecretKeyKey = "SecretKey";
        public const string S3ForcePathStyleKey = "ForcePathStyle";

        public const string RootPathPath = SectionName + ":" + RootPathKey;
        public const string MaxBytesPath = SectionName + ":" + MaxBytesKey;
        public const string ProviderPath = SectionName + ":" + ProviderKey;
        public const string UploadUrlLifetimeSecondsPath = SectionName + ":" + UploadUrlLifetimeSecondsKey;
        public const string CleanupIntervalSecondsPath = SectionName + ":" + CleanupIntervalSecondsKey;
        public const string LocalSigningKeyPath = SectionName + ":" + LocalSectionName + ":" + LocalSigningKeyKey;
        public const string S3EndpointPath = SectionName + ":" + S3SectionName + ":" + S3EndpointKey;
        public const string S3BucketPath = SectionName + ":" + S3SectionName + ":" + S3BucketKey;
        public const string S3RegionPath = SectionName + ":" + S3SectionName + ":" + S3RegionKey;
        public const string S3AccessKeyPath = SectionName + ":" + S3SectionName + ":" + S3AccessKeyKey;
        public const string S3SecretKeyPath = SectionName + ":" + S3SectionName + ":" + S3SecretKeyKey;
        public const string S3ForcePathStylePath = SectionName + ":" + S3SectionName + ":" + S3ForcePathStyleKey;
    }
}
