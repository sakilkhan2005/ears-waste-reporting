import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import { BrowserRouter } from 'react-router-dom'
import App from './App'
import { startAuth } from './auth/session'
import './styles.css'

const queryClient = new QueryClient({ defaultOptions: { queries: { retry: 1, refetchOnWindowFocus: false } } })

const root = createRoot(document.getElementById('root')!)

startAuth().then(ready => {
  if (!ready) return // on the way to Microsoft sign-in
  root.render(
    <StrictMode>
      <QueryClientProvider client={queryClient}>
        <BrowserRouter>
          <App />
        </BrowserRouter>
      </QueryClientProvider>
    </StrictMode>,
  )
}).catch(e => root.render(<p style={{ padding: 24 }}>Sign-in could not start: {String(e?.message ?? e)}</p>))
