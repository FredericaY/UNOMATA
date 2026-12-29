using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Unomata.Gameplay;
using Object = UnityEngine.Object;

namespace Unomata.EditorValidation
{
    // Editor only. The saved scene uses ordinary meshes, URP materials, colliders and existing gameplay.
    public static class Freight03Setup
    {
        public const string Path = "Assets/_Project/Scenes/Sandbox/Freight03.unity";
        const string Sample = "Assets/_Project/Scenes/SampleScene.unity";
        const string Models = "Assets/_Project/Models/Freight03/";
        const string Paints = "Assets/_Project/Materials/Freight03";
        const string Parts = "Assets/_Project/Prefabs/Freight03";
        const string Gate = "FreightGate", Floor = "DeckPlate", Wall = "BayWall03",
                     Low = "CargoStop", High = "RelayCabinet";
        static readonly Dictionary<string,Vector3> Sizes = new Dictionary<string,Vector3>
        {
            { Gate, new Vector3(8,6,1.45f) }, { Floor, new Vector3(4,.205f,4) },
            { Wall, new Vector3(4,6,.826f) }, { Low, new Vector3(2.8f,1.041f,.943f) },
            { High, new Vector3(1.587f,2.263f,1.251f) }
        };

        static void Check(bool ok, string reason)
        {
            if (!ok) throw new InvalidOperationException("Freight03: " + reason);
        }

        static T Load<T>(string path) where T : Object
        {
            var item = AssetDatabase.LoadAssetAtPath<T>(path);
            Check(item != null, "Missing " + path);
            return item;
        }

        static void Folder(string path)
        {
            int index = path.LastIndexOf('/');
            if (!AssetDatabase.IsValidFolder(path))
                Check(AssetDatabase.CreateFolder(path.Substring(0,index),path.Substring(index+1)) != "",path);
        }

        static Material MaterialAsset(string name, string shaderName)
        {
            var shader = Shader.Find(shaderName);
            Check(shader && shader.isSupported && !ShaderUtil.ShaderHasError(shader),shaderName);
            var path = Paints + "/" + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m)
            {
                m = new Material(shader) { name = name };
                AssetDatabase.CreateAsset(m,path);
            }
            Check(m.shader == shader, "Unexpected shader on " + name);
            return m;
        }

        static void Paint(string id, string hex, float metal, float smooth)
        {
            var m = MaterialAsset(id,"Universal Render Pipeline/Lit");
            Check(ColorUtility.TryParseHtmlString("#" + hex, out var color),id);
            m.SetColor("_BaseColor",color);
            m.SetFloat("_Metallic",metal);
            m.SetFloat("_Smoothness",smooth);
            m.enableInstancing = true;
            if (id == "Signal")
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor",color.linear * 2.1f);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            EditorUtility.SetDirty(m);
        }

        static void Box(GameObject root, Vector3 center, Vector3 size, float angle = 0)
        {
            var obj = root;
            if (angle != 0)
            {
                obj = new GameObject("Chamfer");
                obj.transform.SetParent(root.transform,false);
                obj.transform.localPosition = center;
                obj.transform.localRotation = Quaternion.Euler(0,0,angle);
                center = Vector3.zero;
            }
            var box = obj.AddComponent<BoxCollider>();
            box.size = size;
            box.center = center;
        }

        static void Collision(string id,GameObject obj)
        {
            switch (id)
            {
                case Floor: Box(obj,new Vector3(0,-.10f,0),new Vector3(4,.2f,4)); break;
                case Wall: Box(obj,new Vector3(0,3,-.02f),new Vector3(4,6,.8f)); break;
                case Low: Box(obj,new Vector3(0,.515f,0),new Vector3(2.78f,1.03f,.9f)); break;
                case High: Box(obj,new Vector3(0,1.125f,0),new Vector3(1.51f,2.25f,1.15f)); break;
                case Gate:
                    Box(obj,new Vector3(-3.51f,2.20f,0),new Vector3(.98f,4.4f,1.17f));
                    Box(obj,new Vector3(3.51f,2.49f,0),new Vector3(.98f,4.98f,1.17f));
                    Box(obj,new Vector3(.34f,5.5f,0),new Vector3(5.8f,1,1.17f));
                    Box(obj,new Vector3(-2.79f,4.77f,0),new Vector3(1.84f,.92f,1.15f),45f);
                    Box(obj,new Vector3(3.075f,5.055f,0),new Vector3(1.04f,.92f,1.15f),-45f);
                    break;
            }
        }

        static void VerifyPart(string id,GameObject root)
        {
            var mesh = root.GetComponent<MeshFilter>()?.sharedMesh;
            Check(mesh && mesh.vertexCount > 0 && mesh.HasVertexAttribute(VertexAttribute.Normal)
                && mesh.HasVertexAttribute(VertexAttribute.TexCoord0),id+" mesh / normals / UV");
            var renderer = root.GetComponent<MeshRenderer>();
            Check(renderer && renderer.sharedMaterials.Length == mesh.subMeshCount &&
                  renderer.sharedMaterials.All(m=>m && m.shader.isSupported), id+" materials");
            Check((mesh.bounds.size-Sizes[id]).magnitude < .035f &&
                  Mathf.Abs(id == Floor ? mesh.bounds.max.y : mesh.bounds.min.y) < .01f, id+" metric pivot "+mesh.bounds);
            Check(root.GetComponentsInChildren<BoxCollider>().Length == (id == Gate ? 5 : 1),id+" colliders");
        }

        [MenuItem("UNOMATA/Freight 03/Rebuild shared materials and prefabs")]
        public static void BuildParts()
        {
            Check(!EditorApplication.isPlayingOrWillChangePlaymode, "Exit Play Mode first");
            var models = Sizes.Keys.ToDictionary(id=>id,id=>Load<GameObject>(Models+id+".fbx"));
            Folder(Paints);
            Folder(Parts);
            Paint("Porcelain","E7DDCF",.12f,.41f);
            Paint("Bone","B4AC9F",.23f,.38f);
            Paint("Armor","3D4653",.36f,.38f);
            Paint("Gasket","171F2A",.10f,.32f);
            Paint("Steel","76828C",.62f,.46f);
            Paint("Deck","55565F",.10f,.44f);
            Paint("Jade","188B90",.23f,.49f);
            Paint("Signal","66FFF4",0,.45f);
            Paint("Ochre","F3A041",.08f,.38f);
            MaterialAsset("Stratus","UNOMATA/Freight03/CloudDeck");
            var stage = EditorSceneManager.NewPreviewScene();
            try
            {
                foreach (var pair in models)
                {
                    var source = pair.Value.GetComponentsInChildren<MeshFilter>().Single();
                    var obj = new GameObject(pair.Key);
                    SceneManager.MoveGameObjectToScene(obj,stage);
                    obj.AddComponent<MeshFilter>().sharedMesh = source.sharedMesh;
                    obj.AddComponent<MeshRenderer>().sharedMaterials = source.GetComponent<MeshRenderer>().sharedMaterials
                        .Select(m=>Load<Material>(Paints+"/"+(m ? m.name : "missing")+".mat")).ToArray();
                    Collision(pair.Key,obj);
                    VerifyPart(pair.Key,obj);
                    Check(PrefabUtility.SaveAsPrefabAsset(obj,Parts+"/"+pair.Key+".prefab"),pair.Key);
                }
            }
            finally { EditorSceneManager.ClosePreviewScene(stage); }
            AssetDatabase.SaveAssets();
        }

        static GameObject Place(Transform parent, string id, float x, float z, float yaw=0, float y=0)
        {
            var obj = (GameObject)PrefabUtility.InstantiatePrefab(Load<GameObject>(Parts+"/"+id+".prefab"), parent);
            obj.transform.SetPositionAndRotation(new Vector3(x,y,z),Quaternion.Euler(0,yaw,0));
            PrefabUtility.RecordPrefabInstancePropertyModifications(obj.transform);
            return obj;
        }

        static void Concourse(Transform root)
        {
            for (int i=0;i<4;i++)
            for (int j=0;j<8;j++) Place(root,Floor,-6+i*4,-6+j*4);
            // One front-facing bay number. Reverse the other panels to show their service frames.
            Place(root,Gate,0,14);
            Place(root,Wall,-6,14);
            Place(root,Wall,6,14,180);
            Place(root,Gate,0,20,180);
            for(int i=0;i<4;i++)
            {
                Place(root,Wall,-6+i*4,24,180);
                Place(root,Wall,-6+i*4,-8);
            }
            for(int i=0;i<8;i++)
            {
                float z=-6+i*4;
                Place(root,Wall,8,z,-90);
                if (i>=6) Place(root,Wall,-8,z,90);
                if (i>=5) Place(root,Floor,-6,z,0,6.20f);
                for(int n=0;n<3;n++) Place(root,Floor,-2+n*4,z,0,6.20f);
            }
            for(int i=0;i<9;i++) Place(root,Low,-7.55f,-6.6f+i*2.8f,90);
            Place(root,Low,-3.57f,6.45f, -12);
            Place(root,High,4.58f,5.6f,-17);
            Place(root,High,6.62f,10,-90);
            Place(root,Low,5.55f,11.8f,90);
            Place(root,Low,2,22.7f);
        }

        // Flat lane paint follows the floor. The decals have no colliders or gameplay state.
        static void LanePaint(Transform root)
        {
            var quad = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            Check(quad,"Built-in decal plane");
            void Stripe(float x, float z, float w, float length, string paint, float yaw=0)
            {
                var line = new GameObject("Lane / "+paint);
                line.transform.SetParent(root,false);
                line.transform.SetPositionAndRotation(new Vector3(x,.0055f,z),Quaternion.Euler(90,yaw,0));
                line.transform.localScale = new Vector3(w,length,1);
                line.AddComponent<MeshFilter>().sharedMesh = quad;
                var r = line.AddComponent<MeshRenderer>();
                r.sharedMaterial = Load<Material>(Paints+"/"+paint+".mat");
                r.shadowCastingMode = ShadowCastingMode.Off;
            }
            foreach(int side in new[]{-1,1})
            {
                Stripe(side*2.54f,7.9f,.052f,31.6f,"Bone");
                Stripe(side*2.67f,7.9f,.029f,31.6f,"Ochre");
                for(int i=0;i<8;i++) Stripe(side*2.39f,-6.5f+4*i,.19f,.07f,"Bone");
                for(int i=0;i<6;i++) Stripe(side*2.22f,12.8f+.26f*i,.093f,.40f,"Ochre",side*53);
            }
        }

        // Distant freight pylons reuse the backs and edges of the kit. No colliders in the vista.
        static void Skyline(Transform root)
        {
            void Shell(string id,Vector3 p,Vector3 size,float yaw)
            {
                var prefab = Load<GameObject>(Parts+"/"+id+".prefab");
                var obj = new GameObject(id+" / distant");
                obj.transform.SetParent(root,false);
                obj.transform.SetPositionAndRotation(p,Quaternion.Euler(0,yaw,0));
                obj.transform.localScale = size;
                obj.AddComponent<MeshFilter>().sharedMesh = prefab.GetComponent<MeshFilter>().sharedMesh;
                var r = obj.AddComponent<MeshRenderer>();
                r.sharedMaterials = prefab.GetComponent<MeshRenderer>().sharedMaterials;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
            }
            void Pylon(float x, float z, float h)
            {
                var p = new Vector3(x,h,z);
                Shell(Wall,p-Vector3.up*42,new Vector3(.64f,7,2.3f),152);
                Shell(Wall,p+new Vector3(1,-32,1),new Vector3(.26f,5.8f,1.5f),152);
                Shell(Wall,p+new Vector3(-1,-25,-1),new Vector3(.19f,4.8f,.81f),152);
                Shell(High,p-Vector3.up*17,new Vector3(2.1f,6.1f,2.7f),148);
                Shell(Floor,p-Vector3.up*7,new Vector3(1.88f,3,1.43f),-28);
                Shell(Floor,p+new Vector3(-17,-7.08f,0),new Vector3(7.2f,3,.7f),0);
                Shell(Floor,p+new Vector3(-17,-8.1f,0),new Vector3(7.2f,1,.35f),0);
            }
            Pylon(-41,62,13);
            Pylon(-45,79,6);
            Pylon(-72,52,6);
            Pylon(-61,5,16);
            Pylon(-87,-24,10);
        }

        static void LightBay(Scene scene)
        {
            var sun = scene.GetRootGameObjects().Single(x=>x.name=="Directional Light").GetComponent<Light>();
            sun.transform.rotation = Quaternion.Euler(36,54,0);
            sun.color = new Color(1,.926f,.823f);
            sun.intensity = 1.68f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = .85f;
            sun.shadowBias = .12f;
            sun.shadowNormalBias = .27f;
            RenderSettings.sun = sun;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(.58f,.65f,.79f);
            RenderSettings.ambientEquatorColor = new Color(.49f,.49f,.57f);
            RenderSettings.ambientGroundColor = new Color(.38f,.32f,.32f);
            RenderSettings.reflectionIntensity = .58f;
            RenderSettings.skybox = Load<Material>(Paints+"/Stratus.mat");
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogStartDistance = 19;
            RenderSettings.fogEndDistance = 102;
            RenderSettings.fogColor = new Color(.87f,.87f,.96f);
        }

        [MenuItem("UNOMATA/Freight 03/Create new sandbox from SampleScene")]
        public static void CreateScene()
        {
            Check(!EditorApplication.isPlayingOrWillChangePlaymode && SceneManager.sceneCount == 1 &&
                  !SceneManager.GetActiveScene().isDirty, "Requires one clean scene");
            foreach (string id in Sizes.Keys) VerifyPart(id,Load<GameObject>(Parts+"/"+id+".prefab"));
            if (AssetDatabase.LoadMainAssetAtPath(Path))
                Check(System.IO.File.ReadAllBytes(Path).SequenceEqual(System.IO.File.ReadAllBytes(Sample)),
                      "Refusing to replace the existing sandbox");
            else Check(AssetDatabase.CopyAsset(Sample,Path), "Scene copy failed");
            var scene = EditorSceneManager.OpenScene(Path);
            var roots = scene.GetRootGameObjects();
            var range = roots.Single(o=>o.name=="ShootingRange");
            var mech = range.GetComponentsInChildren<EnemyController>().Single(e=>e.name=="Mech Defender 2");
            mech.transform.SetParent(null,true);
            mech.transform.position = new Vector3(.44f,0,9.4f);
            PrefabUtility.RecordPrefabInstancePropertyModifications(mech.transform);
            var link = roots.SelectMany(r=>r.GetComponentsInChildren<HackingTargetLinkView>(true)).Single();
            var binding = new SerializedObject(link);
            var targets = binding.FindProperty("_targets");
            targets.arraySize = 1;
            var anchor = targets.GetArrayElementAtIndex(0);
            anchor.FindPropertyRelative("Enemy").objectReferenceValue = mech;
            anchor.FindPropertyRelative("Body").objectReferenceValue = mech.GetComponent<Collider>();
            binding.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.RecordPrefabInstancePropertyModifications(link);
            Object.DestroyImmediate(roots.Single(o=>o.name=="Ground"));
            Object.DestroyImmediate(range);
            Stage(scene);
        }

        static void Stage(Scene scene)
        {
            Concourse(new GameObject("03 | Heavy freight").transform);
            Skyline(new GameObject("03 | Sky cranes").transform);
            LanePaint(new GameObject("03 | Lane markings").transform);
            LightBay(scene);
            EditorSceneManager.MarkSceneDirty(scene);
            Check(EditorSceneManager.SaveScene(scene),"Saving sandbox");
            EditorSceneManager.OpenScene(Path);
            Debug.Log(Audit());
        }

        public static string Audit()
        {
            var scene = SceneManager.GetActiveScene();
            Check(scene.path == Path && !EditorApplication.isPlaying, "Open Freight03 in Edit Mode");
            var roots = scene.GetRootGameObjects();
            var bay = roots.Single(r=>r.name=="03 | Heavy freight").transform;
            var counts = new Dictionary<string,int>();
            foreach (Transform t in bay)
            {
                string id = PrefabUtility.GetCorrespondingObjectFromSource(t.gameObject).name;
                VerifyPart(id,t.gameObject);
                counts[id] = counts.TryGetValue(id,out int count) ? count+1 : 1;
            }
            Check(Sizes.Keys.All(counts.ContainsKey),"Incomplete set");
            var all = roots.SelectMany(r=>r.GetComponentsInChildren<Transform>(true)).ToArray();
            Check(!all.Any(t=>GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject)>0),"Missing script");
            var link = roots.SelectMany(r=>r.GetComponentsInChildren<HackingTargetLinkView>(true)).Single();
            var anchors = new SerializedObject(link).FindProperty("_targets");
            var enemy = roots.Single(r=>r.GetComponent<EnemyController>()).GetComponent<EnemyController>();
            Check(link.IsConfigured && anchors.arraySize == 1 &&
                  anchors.GetArrayElementAtIndex(0).FindPropertyRelative("Enemy").objectReferenceValue == enemy &&
                  anchors.GetArrayElementAtIndex(0).FindPropertyRelative("Body").objectReferenceValue == enemy.GetComponent<Collider>(),
                  "Invalid Defender binding");
            Check(all.Count(t=>t.GetComponent<EnemyController>())==1 &&
                all.Single(t=>t.GetComponent<HackingController>()).GetComponent<HackingController>().Panel &&
                RenderSettings.skybox && RenderSettings.sun,"Host / target / lighting");
            Physics.SyncTransforms();
            int hits=0;
            foreach(float x in new[]{-4.005f,-4f,-3.995f,-.005f,0,.005f,3.995f,4f,4.005f})
            foreach(float z in new[]{-.005f,0,.005f,3.995f,4f,4.005f})
            {
                Check(Physics.Raycast(new Vector3(x,.1f,z),Vector3.down,out var hit,.15f,1) &&
                      Mathf.Abs(hit.point.y)<.001f,"Deck discontinuity at "+x+", "+z);
                hits++;
            }
            foreach(float z in new[]{14f,20f})
            {
                var p = new Vector3(0,.33f,z-1.2f);
                Check(!Physics.CapsuleCast(p,p+Vector3.up*1.2f,.28f,Vector3.forward,2.4f,1),"Door blocked");
                Check(Physics.Raycast(p+Vector3.right*3.5f,Vector3.forward,2.4f,1),"Door post missing");
            }
            foreach(string id in new[]{Low,High})
            {
                var ob=bay.Cast<Transform>().First(t=>t.name==id && Mathf.Abs(t.position.x)<5);
                var p=ob.position+Vector3.up*(Sizes[id].y*.7f)-Vector3.forward*2;
                Check(Physics.Raycast(p,Vector3.forward,out var hit,3,1) && hit.transform==ob,id+" fails to obstruct");
            }
            return string.Join(", ",counts.Select(p=>p.Key+" x"+p.Value))+" | deck "+hits+" | clear portals, solid posts and cover";
        }
    }
}
