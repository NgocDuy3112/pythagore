import { Route, Routes } from 'react-router-dom'
import { ProtectedRoute } from './auth/AuthContext'
import { Shell } from './components/Shell'
import { DashboardPage } from './pages/DashboardPage'
import { AdminUsersPage } from './pages/AdminUsersPage'
import { DocumentsPage } from './pages/DocumentsPage'
import { QuestionsPage } from './pages/QuestionsPage'
import { ExamsPage } from './pages/ExamsPage'
import { ExamCreatePage } from './pages/ExamCreatePage'
import { ExamTakePage } from './pages/ExamTakePage'
import { ExamResultsPage } from './pages/ExamResultsPage'
import { ProgressPage } from './pages/ProgressPage'
import { LoginPage } from './pages/LoginPage'
import { AuthCallbackPage } from './pages/AuthCallbackPage'

export default function App() {
  return (
    <Routes>
      <Route path="/login" element={<LoginPage />} />
      <Route path="/auth-callback" element={<AuthCallbackPage />} />
      <Route
        element={
          <ProtectedRoute>
            <Shell />
          </ProtectedRoute>
        }
      >
        <Route path="/" element={<DashboardPage />} />
        <Route path="/documents" element={<DocumentsPage />} />
        <Route path="/questions" element={<QuestionsPage />} />
        <Route path="/exams" element={<ExamsPage />} />
        <Route
          path="/exams/new"
          element={
            <ProtectedRoute roles={['Teacher', 'Admin']}>
              <ExamCreatePage />
            </ProtectedRoute>
          }
        />
        <Route path="/exams/take/:id" element={<ExamTakePage />} />
        <Route
          path="/progress"
          element={
            <ProtectedRoute roles={['Student']}>
              <ProgressPage />
            </ProtectedRoute>
          }
        />
        <Route
          path="/exams/:id/results"
          element={
            <ProtectedRoute roles={['Teacher', 'Admin']}>
              <ExamResultsPage />
            </ProtectedRoute>
          }
        />
        <Route
          path="/teacher"
          element={
            <ProtectedRoute roles={['Teacher', 'Admin']}>
              <DashboardPage />
            </ProtectedRoute>
          }
        />
        <Route
          path="/student"
          element={
            <ProtectedRoute roles={['Student', 'Admin']}>
              <DashboardPage />
            </ProtectedRoute>
          }
        />
        <Route
          path="/admin"
          element={
            <ProtectedRoute roles={['Admin']}>
              <AdminUsersPage />
            </ProtectedRoute>
          }
        />
      </Route>
      <Route path="*" element={<div className="p-8 text-center text-slate-500">404 — Không tìm thấy trang</div>} />
    </Routes>
  )
}
