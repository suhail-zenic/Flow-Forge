import { useCallback, useEffect, useRef, useState, type ReactNode } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import { Activity, Copy, Gauge, Plus, Trash2, Workflow as WorkflowIcon, Zap } from 'lucide-react';
import { api } from '../api/client';
import { useExecutionEvents } from '../api/realtime';
import type { Execution, Stats, WorkflowSummary } from '../api/types';
import { NodeIcon, Spinner, StatusIcon, triggerIcon } from '../components/ui';
import { duration, timeAgo, upsert } from '../lib/format';

export default function Dashboard() {
  const navigate = useNavigate();
  const [workflows, setWorkflows] = useState<WorkflowSummary[] | null>(null);
  const [stats, setStats] = useState<Stats | null>(null);
  const [recent, setRecent] = useState<Execution[]>([]);
  const [error, setError] = useState<string | null>(null);
  const refreshTimer = useRef<number | undefined>(undefined);

  const load = useCallback(async () => {
    try {
      const [w, s, r] = await Promise.all([api.workflows(), api.stats(), api.recentExecutions()]);
      setWorkflows(w);
      setStats(s);
      setRecent(r);
      setError(null);
    } catch {
      setError('Could not reach the FlowForge API. Is the backend running on port 5080?');
    }
  }, []);

  useEffect(() => {
    void load();
    return () => window.clearTimeout(refreshTimer.current);
  }, [load]);

  // Live feed: update the run list immediately and refresh aggregates shortly after (debounced).
  useExecutionEvents({
    onExecution: (execution) => {
      setRecent((items) => upsert(items, execution, 12));
      window.clearTimeout(refreshTimer.current);
      refreshTimer.current = window.setTimeout(() => void load(), 600);
    },
  });

  const create = async () => {
    const workflow = await api.createWorkflow({
      name: 'Untitled workflow',
      isActive: false,
      definition: {
        nodes: [{ id: 'start', type: 'trigger.manual', label: 'Manual Trigger', config: {}, position: { x: 0, y: 0 } }],
        edges: [],
      },
    });
    navigate(`/workflows/${workflow.id}`);
  };

  const duplicate = async (id: string) => {
    await api.duplicateWorkflow(id);
    void load();
  };

  const remove = async (workflow: WorkflowSummary) => {
    if (!confirm(`Delete "${workflow.name}" and its run history?`)) return;
    await api.deleteWorkflow(workflow.id);
    void load();
  };

  if (error) return <div className="center-fill text-danger">{error}</div>;
  if (!workflows || !stats) return <Spinner label="Loading workflows…" />;

  return (
    <div className="dashboard">
      <section className="hero">
        <div>
          <h1>Automate anything, visually.</h1>
          <p className="text-muted">
            Connect triggers, APIs and logic on a canvas. FlowForge runs your workflows in the background and streams every step live.
          </p>
        </div>
        <button className="btn btn-primary btn-lg" onClick={create}>
          <Plus size={18} /> New workflow
        </button>
      </section>

      <section className="stat-grid">
        <StatCard icon={<WorkflowIcon size={18} />} label="Workflows" value={stats.workflows} hint={`${stats.activeWorkflows} active`} />
        <StatCard icon={<Zap size={18} />} label="Total runs" value={stats.executions} hint={`${stats.failed} failed`} />
        <StatCard icon={<Activity size={18} />} label="Success rate" value={`${stats.successRate}%`} hint="of finished runs" />
        <StatCard icon={<Gauge size={18} />} label="Avg. duration" value={duration(stats.avgDurationMs)} hint="last 14 days" />
      </section>

      <div className="dashboard-columns">
        <section className="panel">
          <div className="panel-header">
            <h2>Workflows</h2>
            <span className="text-muted">{workflows.length} total</span>
          </div>
          <div className="workflow-grid">
            {workflows.map((w) => (
              <Link key={w.id} to={`/workflows/${w.id}`} className="workflow-card">
                <div className="workflow-card-top">
                  <span className="trigger-chip">
                    <NodeIcon name={triggerIcon(w.triggerType)} size={15} />
                  </span>
                  <span className={`pill ${w.isActive ? 'pill-on' : ''}`}>{w.isActive ? 'Active' : 'Inactive'}</span>
                </div>
                <h3>{w.name}</h3>
                <p className="text-muted clamp-2">{w.description || 'No description'}</p>
                <div className="workflow-card-meta">
                  <span>{w.nodeCount} nodes</span>
                  <span>{w.runCount} runs</span>
                  {w.lastStatus && (
                    <span className="meta-status">
                      <StatusIcon status={w.lastStatus} size={13} /> {timeAgo(w.lastRunAt)}
                    </span>
                  )}
                </div>
                <div className="card-actions" onClick={(e) => e.preventDefault()}>
                  <button className="icon-btn" title="Duplicate" onClick={() => duplicate(w.id)}>
                    <Copy size={14} />
                  </button>
                  <button className="icon-btn danger" title="Delete" onClick={() => remove(w)}>
                    <Trash2 size={14} />
                  </button>
                </div>
              </Link>
            ))}
            <button className="workflow-card new-card" onClick={create}>
              <Plus size={22} />
              <span>Create workflow</span>
            </button>
          </div>
        </section>

        <aside className="side-column">
          <section className="panel">
            <div className="panel-header">
              <h2>Activity</h2>
              <span className="text-muted">14 days</span>
            </div>
            <ActivityChart daily={stats.daily} />
          </section>

          <section className="panel">
            <div className="panel-header">
              <h2>Recent runs</h2>
              <span className="text-muted">live</span>
            </div>
            {recent.length === 0 ? (
              <p className="text-muted empty">No runs yet. Open a workflow and press Run.</p>
            ) : (
              <ul className="run-feed">
                {recent.map((r) => (
                  <li key={r.id}>
                    <Link to={`/workflows/${r.workflowId}?run=${r.id}`}>
                      <StatusIcon status={r.status} />
                      <span className="run-feed-name">{r.workflowName}</span>
                      <span className="text-muted">{r.trigger}</span>
                      <span className="text-muted run-feed-time">{timeAgo(r.createdAt)}</span>
                    </Link>
                  </li>
                ))}
              </ul>
            )}
          </section>
        </aside>
      </div>
    </div>
  );
}

function StatCard({ icon, label, value, hint }: { icon: ReactNode; label: string; value: ReactNode; hint: string }) {
  return (
    <div className="stat-card">
      <div className="stat-icon">{icon}</div>
      <div>
        <div className="stat-label">{label}</div>
        <div className="stat-value">{value}</div>
        <div className="stat-hint">{hint}</div>
      </div>
    </div>
  );
}

function ActivityChart({ daily }: { daily: Stats['daily'] }) {
  const max = Math.max(1, ...daily.map((d) => d.succeeded + d.failed));
  return (
    <div className="chart">
      <div className="chart-bars">
        {daily.map((d) => {
          const day = new Date(d.date + 'T00:00:00');
          return (
            <div
              key={d.date}
              className="chart-col"
              title={`${day.toLocaleDateString(undefined, { month: 'short', day: 'numeric' })}: ${d.succeeded} succeeded, ${d.failed} failed`}
            >
              <div className="chart-stack">
                <div className="bar bar-failed" style={{ height: `${(d.failed / max) * 100}%` }} />
                <div className="bar bar-succeeded" style={{ height: `${(d.succeeded / max) * 100}%` }} />
              </div>
              <span className="chart-label">{day.getDate()}</span>
            </div>
          );
        })}
      </div>
      <div className="chart-legend">
        <span><i className="swatch swatch-succeeded" /> Succeeded</span>
        <span><i className="swatch swatch-failed" /> Failed</span>
        <span className="text-muted">Hover a bar for details</span>
      </div>
    </div>
  );
}
