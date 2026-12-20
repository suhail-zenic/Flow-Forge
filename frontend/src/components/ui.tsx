import {
  Braces,
  CheckCircle2,
  CircleDashed,
  Clock,
  GitBranch,
  Globe,
  Loader2,
  Mail,
  MessageSquare,
  Play,
  ScrollText,
  Timer,
  Webhook,
  XCircle,
  Box,
  type LucideIcon,
} from 'lucide-react';
import type { ExecutionStatus, StepStatus } from '../api/types';

/** Node descriptors name their icon; this maps the names to components. */
const icons: Record<string, LucideIcon> = {
  play: Play,
  webhook: Webhook,
  clock: Clock,
  globe: Globe,
  braces: Braces,
  'git-branch': GitBranch,
  timer: Timer,
  'scroll-text': ScrollText,
  'message-square': MessageSquare,
  mail: Mail,
};

export function NodeIcon({ name, size = 16 }: { name?: string; size?: number }) {
  const Icon = (name && icons[name]) || Box;
  return <Icon size={size} strokeWidth={2} />;
}

const triggerIcons: Record<string, string> = {
  'trigger.manual': 'play',
  'trigger.webhook': 'webhook',
  'trigger.schedule': 'clock',
};
export const triggerIcon = (type?: string | null) => (type ? triggerIcons[type] : undefined);

type AnyStatus = ExecutionStatus | StepStatus;

export function StatusIcon({ status, size = 14 }: { status: AnyStatus; size?: number }) {
  switch (status) {
    case 'succeeded':
      return <CheckCircle2 size={size} className="text-success" />;
    case 'failed':
      return <XCircle size={size} className="text-danger" />;
    case 'running':
      return <Loader2 size={size} className="text-info spin" />;
    case 'queued':
      return <Clock size={size} className="text-muted" />;
    default:
      return <CircleDashed size={size} className="text-muted" />;
  }
}

export function StatusBadge({ status }: { status: AnyStatus }) {
  return (
    <span className={`badge badge-${status}`}>
      <StatusIcon status={status} size={12} />
      {status}
    </span>
  );
}

export function Spinner({ label }: { label?: string }) {
  return (
    <div className="center-fill">
      <Loader2 className="spin text-muted" size={22} />
      {label && <span className="text-muted">{label}</span>}
    </div>
  );
}
