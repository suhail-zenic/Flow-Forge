import { Link, NavLink, Route, Routes } from 'react-router-dom';
import { BookOpen, LayoutDashboard } from 'lucide-react';
import { useLiveStatus } from './api/realtime';
import Dashboard from './pages/Dashboard';
import Editor from './pages/Editor';

export default function App() {
  const live = useLiveStatus();

  return (
    <div className="app">
      <header className="topnav">
        <Link to="/" className="brand">
          <img src="/favicon.svg" alt="" width={26} height={26} />
          <span>FlowForge</span>
        </Link>
        <nav>
          <NavLink to="/" end>
            <LayoutDashboard size={15} /> <span className="nav-label">Dashboard</span>
          </NavLink>
          <a href="/scalar/v1" target="_blank" rel="noreferrer">
            <BookOpen size={15} /> <span className="nav-label">API docs</span>
          </a>
        </nav>
        <div className={`live ${live ? 'on' : ''}`} title={live ? 'Receiving live updates' : 'Connecting to the server…'}>
          <span className="dot" />
          {live ? 'Live' : 'Offline'}
        </div>
      </header>
      <main>
        <Routes>
          <Route path="/" element={<Dashboard />} />
          <Route path="/workflows/:id" element={<Editor />} />
          <Route path="*" element={<div className="center-fill text-muted">Page not found.</div>} />
        </Routes>
      </main>
    </div>
  );
}
