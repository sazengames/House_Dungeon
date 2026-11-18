using System;
using System.Collections.Generic;
using GameCreator.Runtime.Common;
using UnityEngine;

namespace GameCreator.Runtime.Behavior
{
    [Icon(EditorPaths.PACKAGES + "Behavior/Editor/Gizmos/GizmoGraph.png")]
    
    [Serializable]
    public abstract class Graph : ScriptableObject
    {
        #if UNITY_EDITOR

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void InitializeOnLoad()
        {
            string[] guids = UnityEditor.AssetDatabase.FindAssets($"t:{nameof(Graph)}");
            foreach (string guid in guids)
            {
                string path = UnityEditor.AssetDatabase.GUIDToAssetPath(guid);
                Graph asset = UnityEditor.AssetDatabase.LoadAssetAtPath<Graph>(path);
                
                if (asset == null) continue;
                
                asset.m_NodeMap = null;
                asset.m_PortMap = null;
            }
        }
        
        #endif
        
        // EXPOSED MEMBERS: -----------------------------------------------------------------------
        
        [SerializeReference] protected TNode[] m_Nodes = Array.Empty<TNode>();
        [SerializeField] private Parameters m_Data = new Parameters();

        // DEMON INCURSION: editor-only sticky notes and group frames (pure data, ignored at runtime)
        [SerializeField] private GraphNote[] m_Notes = Array.Empty<GraphNote>();
        
        // MEMBERS: -------------------------------------------------------------------------------

        [NonSerialized] private Dictionary<IdString, TNode> m_NodeMap;
        [NonSerialized] private Dictionary<Connection, TNode> m_PortMap;

        // PROPERTIES: ----------------------------------------------------------------------------

        public TNode[] Nodes => this.m_Nodes;

        public Parameters Data => this.m_Data;

        public GraphNote[] Notes => this.m_Notes;

        // PUBIC METHODS: -------------------------------------------------------------------------

        public abstract Status Run(Processor processor);
        public abstract void Abort(Processor processor);
        
        // INTERNAL METHODS: ----------------------------------------------------------------------

        internal TNode GetFromNodeId(IdString nodeId)
        {
            if (this.m_NodeMap == null)
            {
                this.m_NodeMap = new Dictionary<IdString, TNode>();
                foreach (TNode node in this.m_Nodes)
                {
                    this.m_NodeMap[node.Id] = node;
                }
            }
            
            return this.m_NodeMap.TryGetValue(nodeId, out TNode value) 
                ? value
                : null;
        }

        internal TNode GetFromPortId(Connection portId)
        {
            if (this.m_PortMap == null)
            {
                this.m_PortMap = new Dictionary<Connection, TNode>();
                foreach (TNode node in this.m_Nodes)
                {
                    foreach (TInputPort inputPort in node.Ports.Inputs) this.m_PortMap[inputPort.Id] = node;
                    foreach (TOutputPort outputPort in node.Ports.Outputs) this.m_PortMap[outputPort.Id] = node;
                }
            }
            
            return this.m_PortMap.TryGetValue(portId, out TNode value) 
                ? value
                : null;
        }
    }

    // DEMON INCURSION: a sticky note or a group frame drawn behind the nodes in the graph editor
    [Serializable]
    public class GraphNote
    {
        public string m_Id = Guid.NewGuid().ToString("N");
        public bool m_IsGroup;
        public string m_Title = "Note";
        public string m_Text = string.Empty;
        public Rect m_Rect = new Rect(0, 0, 220, 140);
        public Color m_Color = new Color(0.95f, 0.8f, 0.3f, 1f);
    }
}
