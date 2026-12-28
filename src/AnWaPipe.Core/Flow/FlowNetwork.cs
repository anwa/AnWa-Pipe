namespace AnWaPipe.Core.Flow;

/// <summary>
/// Flows in a net of pipes. At every node as much water leaves as arrives, and all ways between two nodes lose the same
/// head. The equations are solved by Newton's method for the heads of the nodes and the flows of the links together.
/// </summary>
internal sealed class FlowNetwork
{
    /// <summary>The surface of the pool, which has the head 0.</summary>
    public const int Pool = 0;

    private const double Tolerance = 1e-7;
    private const double SmallestSlope = 1e-4;

    /// <summary>Gives nodes without a connection to the pool a defined head.</summary>
    private const double Leak = 1e-9;

    private readonly List<(int From, int To, Func<double, (double Loss, double Slope)> Loss)> _links = [];
    private int _nodes = 1;

    public int AddNode() => _nodes++;

    /// <param name="loss">The loss of head in metres for a flow in m³/h, and how much it rises with the flow. A pump has a negative loss.</param>
    public int AddLink(int from, int to, Func<double, (double Loss, double Slope)> loss)
    {
        _links.Add((from, to, loss));
        return _links.Count - 1;
    }

    /// <summary>The flows of the links in m³/h, positive from their first to their second node; null when none was found.</summary>
    public double[]? Solve()
    {
        const int MostSteps = 400;
        const int Undamped = 40;
        double[] flows = [.. _links.Select(_ => 1.0)];
        for (int step = 0; step < MostSteps; step++)
        {
            var matrix = new double[_nodes, _nodes + 1];
            var known = new (double Loss, double Slope)[_links.Count];
            for (int i = 0; i < _links.Count; i++)
            {
                (int from, int to, Func<double, (double Loss, double Slope)> function) = _links[i];
                (double loss, double slope) = function(flows[i]);
                known[i] = (loss, slope = Math.Max(slope, SmallestSlope));
                double constant = flows[i] - (loss / slope);
                matrix[from, from] += 1 / slope;
                matrix[to, to] += 1 / slope;
                matrix[from, to] -= 1 / slope;
                matrix[to, from] -= 1 / slope;
                matrix[from, _nodes] -= constant;
                matrix[to, _nodes] += constant;
            }

            double[] heads = Heads(matrix);
            double change = 0;
            for (int i = 0; i < _links.Count; i++)
            {
                double difference = heads[_links[i].From] - heads[_links[i].To];
                double delta = (difference - known[i].Loss) / known[i].Slope;
                change = Math.Max(change, Math.Abs(delta));
                flows[i] += step < Undamped ? delta : delta / 2;
            }

            if (change < Tolerance)
            {
                return flows;
            }
        }

        return null;
    }

    /// <summary>Solves the linear equations by elimination; the head of the pool is fixed.</summary>
    private double[] Heads(double[,] matrix)
    {
        for (int row = 1; row < _nodes; row++)
        {
            matrix[row, row] += Leak;
        }

        // The matrix is symmetric and its diagonal dominates, so no rows have to be exchanged.
        for (int pivot = 1; pivot < _nodes; pivot++)
        {
            for (int row = pivot + 1; row < _nodes; row++)
            {
                double factor = matrix[row, pivot] / matrix[pivot, pivot];
                if (factor != 0)
                {
                    for (int column = pivot; column <= _nodes; column++)
                    {
                        matrix[row, column] -= factor * matrix[pivot, column];
                    }
                }
            }
        }

        var heads = new double[_nodes];
        for (int row = _nodes - 1; row > 0; row--)
        {
            double sum = matrix[row, _nodes];
            for (int column = row + 1; column < _nodes; column++)
            {
                sum -= matrix[row, column] * heads[column];
            }

            heads[row] = sum / matrix[row, row];
        }

        return heads;
    }
}
