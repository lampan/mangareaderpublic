FROM nginx:alpine

# Install apache2-utils to get htpasswd
RUN apk add --no-cache apache2-utils

# Create a default .htpasswd file (user: admin, pass: mangapassword)
# In production, this should be handled via secrets or volumes
RUN htpasswd -bc /etc/nginx/.htpasswd admin mangapassword

COPY nginx.conf /etc/nginx/nginx.conf
