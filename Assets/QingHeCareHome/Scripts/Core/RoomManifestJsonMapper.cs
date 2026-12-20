namespace QingHeCareHome.Core
{
    public static class RoomManifestJsonMapper
    {
        public static RoomManifestDto ReadRoomManifest(string text) => ContractJsonMapper.Read<RoomManifestDto>(text);
        public static RoomManifestDto ReadBytes(byte[] bytes)
        {
            using var stream=new System.IO.MemoryStream(bytes,false);
            using var reader=new System.IO.StreamReader(stream,System.Text.Encoding.UTF8,true);
            var manifest=ReadRoomManifest(reader.ReadToEnd());
            using var sha=System.Security.Cryptography.SHA256.Create();
            manifest.ContentSha256=System.BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();
            return manifest;
        }

        public static string Write(object dto) => ContractJsonMapper.Write(dto);
    }
}
