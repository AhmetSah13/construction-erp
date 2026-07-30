import { Link } from 'react-router-dom';

/**
 * A placeholder until the Reporting module exists. It is deliberately empty of numbers:
 * a figure shown here would have to come from financial movements that are not implemented
 * yet, and an invented one is worse than none.
 */
export default function DashboardPage() {
  return (
    <section>
      <h2>Dashboard</h2>

      <p>
        Start with <Link to="/projects">Projects</Link> or <Link to="/parties">Parties</Link>.
      </p>

      <p className="state state--empty">
        Financial figures appear here once income, expenses and payments are implemented.
      </p>
    </section>
  );
}
