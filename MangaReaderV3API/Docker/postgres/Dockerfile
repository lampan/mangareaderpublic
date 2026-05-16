FROM postgres:16

# Install necessary extensions
RUN apt-get update && apt-get install -y \
    postgresql-contrib \
    && rm -rf /var/lib/apt/lists/*

# Copy initialization scripts
COPY Scripts/DockerPostgresInit.sql /docker-entrypoint-initdb.d/

# Set environment variables
ENV POSTGRES_USER=mangauser
ENV POSTGRES_PASSWORD=mangapassword
ENV POSTGRES_DB=mangareader

# Expose the PostgreSQL port
EXPOSE 5432

# Set the default command to run when starting the container
CMD ["postgres"] 