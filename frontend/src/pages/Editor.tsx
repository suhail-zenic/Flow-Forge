import { useCallback, useEffect, useMemo, useRef, useState, type DragEvent } from 'react';
import { Link, useParams, useSearchParams } from 'react-router-dom';
import {
  addEdge,
  Background,
  BackgroundVariant,
  Controls,
  MiniMap,
  ReactFlow,
  ReactFlowProvider,
  useEdgesState,
  useNodesState,
  useReactFlow,
  type Connection,
  type Edge,
  type EdgeChange,
  type NodeChange,
  type NodeTypes,
} from '@xyflow/react';
import { ArrowLeft, Loader2, Play, Save } from 'lucide-react';
import { api, ApiError } from '../api/client';
import { useExecutionEvents } from '../api/realtime';
import type {
  EdgeDefinition,
  Execution,
  NodeDescriptor,
  Step,
  StepStatus,
  ValidationIssue,
  WorkflowDefinition,
} from '../api/types';
import { Spinner } from '../components/ui';
import { defaultConfig, EditorContext, nextNodeId, type FlowNode } from '../editor/context';
import FlowNodeView from '../editor/FlowNodeView';
import Inspector from '../editor/Inspector';
import Palette, { DRAG_MIME } from '../editor/Palette';
import RunDialog from '../editor/RunDialog';
import RunsPanel from '../editor/RunsPanel';
import { upsert } from '../lib/format';

const nodeTypes: NodeTypes = { flow: FlowNodeView };

type Toast = { kind: 'success' | 'error'; text: string };

export default function Editor() {
  return (
    <ReactFlowProvider>
      <EditorView />
    </ReactFlowProvider>
  );
}

function toFlowEdge(e: EdgeDefinition): Edge {
  return {
    id: e.id,
    source: e.source,
    target: e.target,
    sourceHandle: e.sourceHandle ?? undefined,
    label: e.sourceHandle ?? undefined,
    className: e.sourceHandle ? `edge-${e.sourceHandle}` : undefined,
  };
}

/** Merges fetched steps with ones received live, never letting a stale snapshot regress a step. */
function mergeSteps(current: Step[], incoming: Step[]): Step[] {
  const byId = new Map(current.map((s) => [s.id, s]));
  for (const step of incoming) {
    const existing = byId.get(step.id);
    if (!existing || existing.status === 'running' || step.status !== 'running') byId.set(step.id, step);
  }
  return [...byId.values()].sort((a, b) => a.order - b.order);
}

function EditorView() {
  const { id = '' } = useParams();
  const [searchParams] = useSearchParams();
  const { screenToFlowPosition, setCenter } = useReactFlow();
  const canvasRef = useRef<HTMLDivElement>(null);

  const [descriptorList, setDescriptorList] = useState<NodeDescriptor[]>([]);
  const descriptors = useMemo(() => Object.fromEntries(descriptorList.map((d) => [d.type, d])), [descriptorList]);

  const [meta, setMeta] = useState({ name: '', description: '', isActive: false });
  const [nodes, setNodes, onNodesChangeBase] = useNodesState<FlowNode>([]);
  const [edges, setEdges, onEdgesChangeBase] = useEdgesState<Edge>([]);
  const [loadState, setLoadState] = useState<'loading' | 'ready' | 'missing'>('loading');
  const [dirty, setDirty] = useState(false);
  const [saving, setSaving] = useState(false);
  const [issues, setIssues] = useState<ValidationIssue[]>([]);
  const [toast, setToast] = useState<Toast | null>(null);

  const [executions, setExecutions] = useState<Execution[]>([]);
  const [selectedRun, setSelectedRun] = useState<string | null>(searchParams.get('run'));
  const [stepsByRun, setStepsByRun] = useState<Record<string, Step[]>>({});
  const [inputByRun, setInputByRun] = useState<Record<string, unknown>>({});
  const [runsOpen, setRunsOpen] = useState(searchParams.has('run'));
  const [runDialogPayload, setRunDialogPayload] = useState<string | null>(null);

  // ---------- loading ----------
  useEffect(() => {
    let cancelled = false;
    Promise.all([api.nodes(), api.workflow(id), api.workflowExecutions(id)])
      .then(([nodeTypesList, workflow, runs]) => {
        if (cancelled) return;
        setDescriptorList(nodeTypesList);
        setMeta({ name: workflow.name, description: workflow.description ?? '', isActive: workflow.isActive });
        setNodes(
          workflow.definition.nodes.map((n) => ({
            id: n.id,
            type: 'flow',
            position: n.position,
            data: { nodeType: n.type, label: n.label ?? '', config: n.config ?? {} },
          })),
        );
        setEdges(workflow.definition.edges.map(toFlowEdge));
        setExecutions(runs);
        setSelectedRun((current) => current ?? runs[0]?.id ?? null);
        setLoadState('ready');
      })
      .catch(() => !cancelled && setLoadState('missing'));
    return () => {
      cancelled = true;
    };
  }, [id, setNodes, setEdges]);

  // ---------- derived state ----------
  const definition = useCallback(
    (): WorkflowDefinition => ({
      nodes: nodes.map((n) => ({
        id: n.id,
        type: n.data.nodeType,
        label: n.data.label,
        config: n.data.config,
        position: { x: Math.round(n.position.x), y: Math.round(n.position.y) },
      })),
      edges: edges.map((e) => ({ id: e.id, source: e.source, target: e.target, sourceHandle: e.sourceHandle ?? null })),
    }),
    [nodes, edges],
  );

  const triggerNode = nodes.find((n) => descriptors[n.data.nodeType]?.category === 'trigger');
  const selectedNodes = nodes.filter((n) => n.selected);
  const selectedNode = selectedNodes.length === 1 ? selectedNodes[0] : null;

  const statuses = useMemo(() => {
    const map: Record<string, StepStatus> = {};
    for (const step of (selectedRun && stepsByRun[selectedRun]) || []) map[step.nodeId] = step.status;
    return map;
  }, [selectedRun, stepsByRun]);

  const issuesByNode = useMemo(() => {
    const map: Record<string, string[]> = {};
    for (const issue of issues) if (issue.nodeId) (map[issue.nodeId] ??= []).push(issue.message);
    return map;
  }, [issues]);

  // Edges light up along the path a run actually took.
  const displayEdges = useMemo(
    () =>
      edges.map((e) => {
        const source = statuses[e.source];
        const target = statuses[e.target];
        const className = [
          e.className,
          source === 'succeeded' && target && target !== 'skipped' && 'edge-traversed',
          target === 'skipped' && 'edge-skipped',
        ]
          .filter(Boolean)
          .join(' ');
        return { ...e, animated: target === 'running', className };
      }),
    [edges, statuses],
  );

  // ---------- live validation (ignores pure layout changes) ----------
  const structureKey = useMemo(
    () => JSON.stringify({ n: nodes.map((n) => [n.id, n.data.nodeType, n.data.config]), e: edges.map((e) => [e.source, e.target, e.sourceHandle]) }),
    [nodes, edges],
  );
  useEffect(() => {
    if (loadState !== 'ready') return;
    const timer = setTimeout(() => {
      api.validate(definition()).then((r) => setIssues(r.issues)).catch(() => {});
    }, 500);
    return () => clearTimeout(timer);
  }, [structureKey, loadState]); // `definition` is intentionally omitted: structureKey captures what matters.

  // ---------- run tracking ----------
  useEffect(() => {
    if (!selectedRun) return;
    api
      .execution(selectedRun)
      .then((detail) => {
        setStepsByRun((m) => ({ ...m, [detail.execution.id]: mergeSteps(m[detail.execution.id] ?? [], detail.steps) }));
        setInputByRun((m) => ({ ...m, [detail.execution.id]: detail.input }));
        setExecutions((list) => upsert(list, detail.execution));
      })
      .catch(() => {});
  }, [selectedRun]);

  useExecutionEvents(
    {
      onExecution: (execution) => {
        if (execution.workflowId !== id) return;
        setExecutions((list) => upsert(list, execution));
        // When a run finishes, re-read it once to pick up anything sent before we subscribed.
        if (execution.id === selectedRun && (execution.status === 'succeeded' || execution.status === 'failed')) {
          api.execution(execution.id).then((d) => setStepsByRun((m) => ({ ...m, [d.execution.id]: mergeSteps(m[d.execution.id] ?? [], d.steps) })));
        }
      },
      onStep: (step) => setStepsByRun((m) => ({ ...m, [step.executionId]: mergeSteps(m[step.executionId] ?? [], [step]) })),
    },
    id,
  );

  // ---------- toasts ----------
  useEffect(() => {
    if (!toast) return;
    const timer = setTimeout(() => setToast(null), 3500);
    return () => clearTimeout(timer);
  }, [toast]);

  // ---------- graph editing ----------
  const onNodesChange = useCallback(
    (changes: NodeChange<FlowNode>[]) => {
      onNodesChangeBase(changes);
      if (changes.some((c) => c.type !== 'select' && c.type !== 'dimensions')) setDirty(true);
    },
    [onNodesChangeBase],
  );

  const onEdgesChange = useCallback(
    (changes: EdgeChange<Edge>[]) => {
      onEdgesChangeBase(changes);
      if (changes.some((c) => c.type !== 'select')) setDirty(true);
    },
    [onEdgesChangeBase],
  );

  const onConnect = useCallback(
    (connection: Connection) => {
      const handle = connection.sourceHandle ?? undefined;
      setEdges((current) =>
        addEdge(
          {
            ...connection,
            id: `e-${connection.source}-${handle ?? 'out'}-${connection.target}`,
            label: handle,
            className: handle ? `edge-${handle}` : undefined,
          },
          current,
        ),
      );
      setDirty(true);
    },
    [setEdges],
  );

  const isValidConnection = useCallback(
    (c: Connection | Edge) => {
      if (c.source === c.target) return false;
      const target = nodes.find((n) => n.id === c.target);
      return descriptors[target?.data.nodeType ?? '']?.category !== 'trigger';
    },
    [nodes, descriptors],
  );

  const addNode = useCallback(
    (type: string, position?: { x: number; y: number }) => {
      const descriptor = descriptors[type];
      if (!descriptor) return;
      if (descriptor.category === 'trigger' && triggerNode) {
        setToast({ kind: 'error', text: 'A workflow can only have one trigger. Delete the current one first.' });
        return;
      }

      let at = position;
      if (!at) {
        const rect = canvasRef.current!.getBoundingClientRect();
        const center = screenToFlowPosition({ x: rect.left + rect.width / 2, y: rect.top + rect.height / 2 });
        at = { x: center.x - 110 + Math.random() * 40, y: center.y - 30 + Math.random() * 40 };
      }

      const newNode: FlowNode = {
        id: nextNodeId(type, nodes.map((n) => n.id)),
        type: 'flow',
        position: at,
        selected: true,
        data: { nodeType: type, label: descriptor.displayName, config: defaultConfig(descriptor) },
      };
      setNodes((current) => [...current.map((n) => ({ ...n, selected: false })), newNode]);
      setDirty(true);
    },
    [descriptors, triggerNode, nodes, screenToFlowPosition, setNodes],
  );

  const onDrop = (event: DragEvent) => {
    event.preventDefault();
    const type = event.dataTransfer.getData(DRAG_MIME);
    if (!type) return;
    const p = screenToFlowPosition({ x: event.clientX, y: event.clientY });
    addNode(type, { x: p.x - 110, y: p.y - 30 });
  };

  const updateNode = (nodeId: string, patch: { label?: string; config?: Record<string, string | null> }) => {
    setNodes((current) => current.map((n) => (n.id === nodeId ? { ...n, data: { ...n.data, ...patch } } : n)));
    setDirty(true);
  };

  const deleteNode = (nodeId: string) => {
    setNodes((current) => current.filter((n) => n.id !== nodeId));
    setEdges((current) => current.filter((e) => e.source !== nodeId && e.target !== nodeId));
    setDirty(true);
  };

  const focusNode = (nodeId: string) => {
    const node = nodes.find((n) => n.id === nodeId);
    if (!node) return;
    setNodes((current) => current.map((n) => ({ ...n, selected: n.id === nodeId })));
    void setCenter(node.position.x + 110, node.position.y + 30, { zoom: 1.1, duration: 400 });
  };

  // ---------- persistence ----------
  const save = useCallback(
    async (overrides: { isActive?: boolean } = {}): Promise<boolean> => {
      setSaving(true);
      try {
        const saved = await api.updateWorkflow(id, {
          name: meta.name.trim() || 'Untitled workflow',
          description: meta.description,
          isActive: overrides.isActive ?? meta.isActive,
          definition: definition(),
        });
        setMeta({ name: saved.name, description: saved.description ?? '', isActive: saved.isActive });
        setDirty(false);
        return true;
      } catch (e) {
        if (e instanceof ApiError && e.issues.length) setIssues(e.issues);
        setToast({ kind: 'error', text: e instanceof Error ? e.message : 'Save failed' });
        return false;
      } finally {
        setSaving(false);
      }
    },
    [id, meta, definition],
  );

  const toggleActive = async () => {
    const next = !meta.isActive;
    if (await save({ isActive: next }))
      setToast({ kind: 'success', text: next ? 'Workflow activated: webhooks and schedules are live.' : 'Workflow deactivated.' });
  };

  const startRun = async (payload?: unknown) => {
    setRunDialogPayload(null);
    try {
      const { executionId } = await api.run(id, payload);
      setStepsByRun((m) => ({ ...m, [executionId]: m[executionId] ?? [] }));
      setSelectedRun(executionId);
      setRunsOpen(true);
    } catch (e) {
      if (e instanceof ApiError && e.issues.length) setIssues(e.issues);
      setToast({ kind: 'error', text: e instanceof Error ? e.message : 'Run failed to start' });
    }
  };

  const run = async () => {
    if (dirty && !(await save())) return;
    const triggerType = triggerNode?.data.nodeType;
    if (triggerType === 'trigger.manual') {
      const sample = triggerNode!.data.config.samplePayload ?? descriptors['trigger.manual']?.fields[0]?.default ?? '';
      setRunDialogPayload(sample);
    } else if (triggerType === 'trigger.webhook') {
      setRunDialogPayload('{\n  "severity": "critical",\n  "service": "payments-api",\n  "message": "Health check failing"\n}');
    } else {
      await startRun();
    }
  };

  // Ctrl/Cmd+S saves; warn before leaving with unsaved changes.
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => {
      if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 's') {
        e.preventDefault();
        void save().then((ok) => ok && setToast({ kind: 'success', text: 'Saved' }));
      }
    };
    const onUnload = (e: BeforeUnloadEvent) => {
      if (dirty) e.preventDefault();
    };
    window.addEventListener('keydown', onKey);
    window.addEventListener('beforeunload', onUnload);
    return () => {
      window.removeEventListener('keydown', onKey);
      window.removeEventListener('beforeunload', onUnload);
    };
  }, [save, dirty]);

  if (loadState === 'loading') return <Spinner label="Loading workflow…" />;
  if (loadState === 'missing')
    return (
      <div className="center-fill">
        <p className="text-muted">This workflow doesn't exist or the API is unreachable.</p>
        <Link className="btn" to="/">Back to dashboard</Link>
      </div>
    );

  const errorCount = issues.filter((i) => i.severity === 'error').length;

  return (
    <EditorContext.Provider value={{ descriptors, statuses, issues: issuesByNode }}>
      <div className={`editor ${runsOpen ? 'runs-open' : ''}`}>
        <div className="editor-bar">
          <Link to="/" className="icon-btn" title="Back to dashboard">
            <ArrowLeft size={16} />
          </Link>
          <input
            className="title-input"
            value={meta.name}
            onChange={(e) => {
              setMeta({ ...meta, name: e.target.value });
              setDirty(true);
            }}
          />
          <span className={`save-state ${dirty ? 'dirty' : ''}`}>{saving ? 'Saving…' : dirty ? 'Unsaved changes' : 'All changes saved'}</span>
          {errorCount > 0 && <span className="issue-count">{errorCount} problem{errorCount > 1 ? 's' : ''}</span>}
          <span className="spacer" />
          <label className="switch" title="Active workflows respond to webhooks and schedules">
            <input type="checkbox" checked={meta.isActive} onChange={toggleActive} />
            <span className="switch-track" />
            {meta.isActive ? 'Active' : 'Inactive'}
          </label>
          <button className="btn" onClick={() => save().then((ok) => ok && setToast({ kind: 'success', text: 'Saved' }))} disabled={saving}>
            {saving ? <Loader2 size={14} className="spin" /> : <Save size={14} />} Save
          </button>
          <button className="btn btn-run" onClick={run} disabled={saving}>
            <Play size={14} /> Run
          </button>
        </div>

        <Palette descriptors={descriptorList} onAdd={(type) => addNode(type)} />

        <div className="canvas" ref={canvasRef} onDrop={onDrop} onDragOver={(e) => { e.preventDefault(); e.dataTransfer.dropEffect = 'move'; }}>
          <ReactFlow
            nodes={nodes}
            edges={displayEdges}
            nodeTypes={nodeTypes}
            onNodesChange={onNodesChange}
            onEdgesChange={onEdgesChange}
            onConnect={onConnect}
            isValidConnection={isValidConnection}
            colorMode="dark"
            fitView
            fitViewOptions={{ padding: 0.25, maxZoom: 1.1 }}
            snapToGrid
            snapGrid={[10, 10]}
            deleteKeyCode={['Backspace', 'Delete']}
            minZoom={0.2}
          >
            <Background variant={BackgroundVariant.Dots} gap={20} size={1.2} />
            <Controls showInteractive={false} />
            <MiniMap pannable zoomable nodeColor={(n) => descriptors[(n as FlowNode).data.nodeType]?.color ?? '#64748b'} maskColor="rgba(8,10,15,0.7)" />
          </ReactFlow>
          {nodes.length === 0 && <div className="canvas-empty">Drag a trigger from the left to get started.</div>}
        </div>

        <Inspector
          node={selectedNode}
          descriptor={selectedNode ? descriptors[selectedNode.data.nodeType] : undefined}
          otherNodeIds={nodes.filter((n) => n.id !== selectedNode?.id && descriptors[n.data.nodeType]?.category !== 'trigger').map((n) => n.id)}
          onNodeChange={updateNode}
          onDelete={deleteNode}
          workflow={{ id, name: meta.name, description: meta.description, triggerType: triggerNode?.data.nodeType }}
          onWorkflowChange={(patch) => {
            setMeta({ ...meta, ...patch });
            setDirty(true);
          }}
          issues={issues}
          onSelectNode={focusNode}
        />

        <RunsPanel
          open={runsOpen}
          onToggle={() => setRunsOpen(!runsOpen)}
          executions={executions}
          selectedId={selectedRun}
          onSelect={setSelectedRun}
          steps={(selectedRun && stepsByRun[selectedRun]) || []}
          input={selectedRun ? inputByRun[selectedRun] : undefined}
          descriptors={descriptors}
          onFocusNode={focusNode}
        />

        {runDialogPayload !== null && (
          <RunDialog initialPayload={runDialogPayload} onRun={(payload) => void startRun(payload)} onClose={() => setRunDialogPayload(null)} />
        )}
        {toast && <div className={`toast toast-${toast.kind}`}>{toast.text}</div>}
      </div>
    </EditorContext.Provider>
  );
}
