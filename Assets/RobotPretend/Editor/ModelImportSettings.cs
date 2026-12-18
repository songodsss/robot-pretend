using UnityEditor;

namespace RobotPretend.EditorTools
{
    /// <summary>
    /// Blender에서 만든 FBX를 가져올 때 설정을 자동으로 맞춘다.
    /// - Bake Axis Conversion: 모델이 누워 보이는 문제 방지
    /// - 공장 조각에는 충돌체(Mesh Collider)를 자동으로 붙인다
    /// </summary>
    public class ModelImportSettings : AssetPostprocessor
    {
        const string ArtRoot = "Assets/RobotPretend/Art/Models/";

        void OnPreprocessModel()
        {
            if (!assetPath.StartsWith(ArtRoot)) return;
            var importer = (ModelImporter)assetImporter;
            importer.bakeAxisConversion = true;
            importer.globalScale = 1f;
            importer.importAnimation = false;
            importer.importCameras = false;
            importer.importLights = false;

            bool isKitPiece = assetPath.StartsWith(ArtRoot + "FactoryKit/");
            importer.addCollider = isKitPiece;
            importer.isReadable = isKitPiece; // 경비 로봇 길 지도(NavMesh)를 만들 때 필요
        }
    }
}
