import { useEffect, useRef, useSyncExternalStore } from 'react';
import { HubConnection, HubConnectionBuilder, HubConnectionState, LogLevel } from '@microsoft/signalr';
import type { Execution, Step } from './types';

/** One shared SignalR connection for the whole app. */
let connection: HubConnection | null = null;
let ready: Promise<void> = Promise.resolve();
const listeners = new Set<() => void>();
const notify = () => listeners.forEach((l) => l());

function getConnection(): HubConnection {
  if (connection) return connection;

  connection = new HubConnectionBuilder()
    .withUrl('/hubs/executions')
    .withAutomaticReconnect()
    .configureLogging(LogLevel.Warning)
    .build();

  connection.onreconnecting(notify);
  connection.onreconnected(notify);
  connection.onclose(notify);

  const start = async (): Promise<void> => {
    try {
      await connection!.start();
    } catch {
      // The API may still be starting; keep retrying in the background.
      await new Promise((r) => setTimeout(r, 3000));
      return start();
    } finally {
      notify();
    }
  };
  ready = start();
  return connection;
}

/** Whether the live connection is up, for the indicator in the header. */
export function useLiveStatus(): boolean {
  return useSyncExternalStore(
    (listener) => {
      getConnection();
      listeners.add(listener);
      return () => listeners.delete(listener);
    },
    () => connection?.state === HubConnectionState.Connected,
  );
}

interface Handlers {
  onExecution?: (execution: Execution) => void;
  onStep?: (step: Step) => void;
}

/**
 * Subscribes to execution events. Pass a workflow id to also get step-level events for it.
 * The handlers can change on every render without causing a resubscribe.
 */
export function useExecutionEvents(handlers: Handlers, workflowId?: string) {
  const ref = useRef(handlers);
  ref.current = handlers;

  useEffect(() => {
    const hub = getConnection();
    const onExecution = (e: Execution) => ref.current.onExecution?.(e);
    const onStep = (s: Step) => ref.current.onStep?.(s);
    let active = true;
    const watch = () => {
      if (active && workflowId && hub.state === HubConnectionState.Connected)
        hub.invoke('WatchWorkflow', workflowId).catch(() => {});
    };

    hub.on('ExecutionUpdated', onExecution);
    hub.on('StepUpdated', onStep);
    hub.onreconnected(watch);
    void ready.then(watch);

    return () => {
      active = false;
      hub.off('ExecutionUpdated', onExecution);
      hub.off('StepUpdated', onStep);
      if (workflowId && hub.state === HubConnectionState.Connected) hub.invoke('UnwatchWorkflow', workflowId).catch(() => {});
    };
  }, [workflowId]);
}
