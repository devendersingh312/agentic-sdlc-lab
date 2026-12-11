import { RegisterPage } from './auth/RegisterPage';

export function App() {
  if (window.location.pathname === '/register') {
    return <RegisterPage />;
  }

  return (
    <main>
      <h1>DocFlow</h1>
    </main>
  );
}
